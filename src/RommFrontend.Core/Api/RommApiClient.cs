using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using RommFrontend.Core.Json;
using RommFrontend.Core.Library;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;

namespace RommFrontend.Core.Api;

public sealed class RommApiException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    public HttpStatusCode? StatusCode { get; } = status;
}

/// <summary>
/// Thin client for the RomM REST API. Supports username/password (OAuth2 password grant,
/// falling back to HTTP Basic) and RomM client API tokens (sent as Bearer).
/// </summary>
public sealed class RommApiClient : IDisposable
{
    private const string Scopes = "me.read roms.read platforms.read firmware.read assets.read roms.user.read roms.user.write assets.write devices.read devices.write";
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string? _username;
    private readonly string? _secret;
    private readonly bool _secretIsToken;
    private readonly SemaphoreSlim _authLock = new(1, 1);
    private bool _authenticated;
    private int _signIns;   // how many times a token has been asked for: a request that fails with an old one can tell it has been renewed since

    public RommApiClient(string serverUrl, string? username, string? secret, bool secretIsToken, HttpMessageHandler? handler = null)
    {
        _baseUrl = NormalizeUrl(serverUrl);
        _username = username;
        _secret = secret;
        _secretIsToken = secretIsToken;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = Timeout.InfiniteTimeSpan; // downloads can be long; use cancellation tokens
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
    }

    public string BaseUrl => _baseUrl;

    public static string NormalizeUrl(string url)
    {
        url = url.Trim().TrimEnd('/');
        if (!url.Contains("://")) url = "http://" + url;
        return url;
    }

    public async Task EnsureAuthenticatedAsync(CancellationToken ct = default)
    {
        if (_authenticated) return;
        await _authLock.WaitAsync(ct);
        try
        {
            if (_authenticated) return;
            if (_secretIsToken)
            {
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _secret);
            }
            else
            {
                try { await LoginWithTokenAsync(ct); }
                catch (RommApiException) when (!string.IsNullOrEmpty(_username))
                {
                    // Older servers / token endpoint disabled: use HTTP Basic.
                    string raw = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{_username}:{_secret}"));
                    _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", raw);
                }
            }
            _authenticated = true;
        }
        finally { _authLock.Release(); }
    }

    /// <summary>
    /// Permission to read collections (the player's own, smart and automatic ones). Without it RomM answers every collections request with
    /// 403 Forbidden, so the Collections page stayed empty. A server that does not know the permission refuses a sign-in that asks for it,
    /// so the sign-in then asks again without it (such a server has no use for it either).
    /// </summary>
    private const string CollectionsScope = " collections.read";

    private async Task LoginWithTokenAsync(CancellationToken ct)
    {
        string token;
        try { token = await RequestTokenAsync(Scopes + CollectionsScope, ct); }
        catch (RommApiException) { token = await RequestTokenAsync(Scopes, ct); }
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Interlocked.Increment(ref _signIns);
    }

    private async Task<string> RequestTokenAsync(string scope, CancellationToken ct)
    {
        using (FormUrlEncodedContent content = new(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["username"] = _username ?? "",
            ["password"] = _secret ?? "",
            ["scope"] = scope,
        }))
        {
            using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/api/token") { Content = content }, ct))
            {
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (!resp.IsSuccessStatusCode)
                    throw new RommApiException($"Login failed ({(int)resp.StatusCode}). Check username/password.", resp.StatusCode);
                using (JsonDocument doc = JsonDocument.Parse(body))
                {
                    return doc.RootElement.GetProperty("access_token").GetString() ?? "";
                }
            }
        }
    }

    private AuthenticationHeaderValue? _writeAuth;

    /// <summary>
    /// What to send when adding files to the library. The usual sign-in asks only for what browsing and saving need, so a second,
    /// separate token that also holds the permission to add files is used for uploads alone (an API key keeps its own permissions).
    /// </summary>
    private async Task<AuthenticationHeaderValue> WriteAuthAsync(CancellationToken ct)
    {
        await EnsureAuthenticatedAsync(ct);
        if (_secretIsToken || _http.DefaultRequestHeaders.Authorization?.Scheme == "Basic") return _http.DefaultRequestHeaders.Authorization!;
        if (_writeAuth is not null) return _writeAuth;
        try { _writeAuth = new AuthenticationHeaderValue("Bearer", await RequestTokenAsync(Scopes + " roms.write", ct)); }
        catch (RommApiException)
        {
            throw new RommApiException("Your RomM account isn't allowed to add files to the library, so nothing was uploaded.");
        }
        return _writeAuth;
    }

    private async Task<HttpResponseMessage> SendRawAsync(Func<HttpRequestMessage> make, CancellationToken ct,
        HttpCompletionOption option = HttpCompletionOption.ResponseContentRead)
    {
        HttpRequestMessage request = make();
        bool reliesOnSignIn = request.Headers.Authorization is null && _http.DefaultRequestHeaders.Authorization is { Scheme: "Bearer" };   // it carries no sign-in of its own
        int signIns = Volatile.Read(ref _signIns);
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(request, option, ct); }
        catch (HttpRequestException ex) { throw new RommApiException($"Cannot reach {_baseUrl}: {ex.Message}", null, ex); }

        // The access token RomM gave at sign-in expires (after about half an hour): the app stays open far longer, so a 401 that comes after a
        // password sign-in asks for a new token once and sends the request again, instead of failing a download or a sync with "401 Unauthorized".
        if (resp.StatusCode != HttpStatusCode.Unauthorized || !reliesOnSignIn || _secretIsToken || string.IsNullOrEmpty(_username)) return resp;
        resp.Dispose();
        await RenewSignInAsync(signIns, ct);
        try { return await _http.SendAsync(make(), option, ct); }
        catch (HttpRequestException ex) { throw new RommApiException($"Cannot reach {_baseUrl}: {ex.Message}", null, ex); }
    }

    /// <summary>Signs in again with the saved password when the token that just failed is still the one in use (another request may have renewed it already).</summary>
    private async Task RenewSignInAsync(int failedAt, CancellationToken ct)
    {
        await _authLock.WaitAsync(ct);
        try
        {
            if (_signIns != failedAt) return;   // another request already renewed it
            await LoginWithTokenAsync(ct);
            _writeAuth = null;   // the separate upload token expires the same way: it is asked for again when next needed
        }
        finally { _authLock.Release(); }
    }

    private async Task<T> GetJsonAsync<T>(string path, CancellationToken ct)
    {
        await EnsureAuthenticatedAsync(ct);
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Get, _baseUrl + path), ct))
        {
            if (!resp.IsSuccessStatusCode)
                throw new RommApiException($"GET {path} failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
            await using (Stream s = await resp.Content.ReadAsStreamAsync(ct))
            {
                return (await CoreJson.DeserializeAsync<T>(s, ct))!;
            }
        }
    }

    public async Task<bool> TestConnectionAsync(CancellationToken ct = default)
    {
        await GetJsonAsync<JsonElement>("/api/platforms", ct);
        return true;
    }

    public Task<List<RommPlatform>> GetPlatformsAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<RommPlatform>>("/api/platforms", ct);

    /// <summary>Pages through every ROM. Handles both paged ({items,total}) and bare-array responses.</summary>
    public async Task<List<RommRom>> GetAllRomsAsync(IProgress<(int done, int total)>? progress = null, CancellationToken ct = default)
    {
        const int pageSize = 500;
        List<RommRom> all = new();
        for (int offset = 0; ; offset += pageSize)
        {
            JsonElement el = await GetJsonAsync<JsonElement>($"/api/roms?limit={pageSize}&offset={offset}&order_by=name&order_dir=asc", ct);
            List<RommRom> items; int total;
            if (el.ValueKind == JsonValueKind.Array)
            {
                items = el.ToObject<List<RommRom>>() ?? new();
                total = items.Count < pageSize ? offset + items.Count : int.MaxValue;
            }
            else
            {
                RommPage<RommRom> page = el.ToObject<RommPage<RommRom>>() ?? new();
                items = page.Items; total = page.Total;
            }
            all.AddRange(items);
            progress?.Report((all.Count, total == int.MaxValue ? all.Count : total));
            if (items.Count == 0 || items.Count < pageSize || all.Count >= total) break;
        }
        return all;
    }

    public Task<List<RommFirmware>> GetFirmwareAsync(int platformId, CancellationToken ct = default) =>
        GetJsonAsync<List<RommFirmware>>($"/api/firmware?platform_id={platformId}", ct);

    public string RomContentPath(RommRom rom) =>
        $"/api/roms/{rom.Id}/content/{Uri.EscapeDataString(rom.FsName)}";

    /// <summary>
    /// Content URL for a ROM, optionally limited to specific files (<c>file_ids</c>) so extras such as soundtracks
    /// are not bundled into the download. A single selected file comes back as the file itself, not a zip.
    /// </summary>
    public string RomContentPath(int romId, string fileName, IReadOnlyList<int>? fileIds)
    {
        string path = $"/api/roms/{romId}/content/{Uri.EscapeDataString(fileName)}";
        return fileIds is { Count: > 0 } ? $"{path}?file_ids={string.Join(',', fileIds)}" : path;
    }

    // ---------------- saves and states ----------------

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string path, Func<HttpContent?> content, CancellationToken ct)
    {
        await EnsureAuthenticatedAsync(ct);
        HttpRequestMessage? request = null;
        try
        {
            // The request owns the file stream of an upload; disposing it releases the file (the emulator or a later sync may need it).
            using (HttpResponseMessage resp = await SendRawAsync(() => request = new HttpRequestMessage(method, _baseUrl + path) { Content = content() }, ct))
            {
                if (!resp.IsSuccessStatusCode)
                    throw new RommApiException($"{method} {path.Split('?')[0]} failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
                await using (Stream s = await resp.Content.ReadAsStreamAsync(ct))
                {
                    return (await CoreJson.DeserializeAsync<T>(s, ct))!;
                }
            }
        }
        finally { request?.Dispose(); }
    }

    private static MultipartFormDataContent FileForm(string field, string fileName, string filePath)
    {
        MultipartFormDataContent form = new();
        form.Add(new StreamContent(File.OpenRead(filePath)), field, fileName);
        return form;
    }

    /// <summary>
    /// Adds a file to a game's folder on the server (into <paramref name="folder"/>, such as "update"), in chunks, the way RomM's
    /// own page does. A game that is a single file on the server is moved into a folder of its own by RomM first. Needs the
    /// permission to add files; a file with that name already there is left as it is (the call then does nothing).
    /// </summary>
    public async Task UploadRomFileAsync(int platformId, int romId, string folder, string filePath, string fileName,
        IProgress<(long done, long? total)>? progress, CancellationToken ct = default)
    {
        AuthenticationHeaderValue auth = await WriteAuthAsync(ct);
        long total = new FileInfo(filePath).Length;
        int chunks = total == 0 ? 0 : (int)((total + UploadChunkBytes - 1) / UploadChunkBytes);
        long chunkSize = chunks == 0 ? 0 : (total + chunks - 1) / chunks;   // the server expects equal chunks and a shorter last one

        string startBody;
        using (MemoryStream ms = new())
        {
            using (Utf8JsonWriter w = new(ms))
            {
                w.WriteStartObject();
                w.WriteNumber("rom_id", romId);
                w.WriteString("folder", folder);
                w.WriteString("filename", fileName);
                w.WriteBoolean("overwrite", false);
                w.WriteEndObject();
            }
            startBody = Encoding.UTF8.GetString(ms.ToArray());
        }

        using (HttpResponseMessage start = await SendRawAsync(() =>
        {
            HttpRequestMessage req = new(HttpMethod.Post, _baseUrl + "/api/roms/upload/start") { Content = new StringContent(startBody, Encoding.UTF8, "application/json") };
            req.Headers.Authorization = auth;
            req.Headers.Add("x-upload-platform", platformId.ToString());
            req.Headers.Add("x-upload-filename", Uri.EscapeDataString(fileName));
            req.Headers.Add("x-upload-total-size", total.ToString());
            req.Headers.Add("x-upload-total-chunks", chunks.ToString());
            return req;
        }, ct))
        {
            if (start.StatusCode == HttpStatusCode.Conflict) return;   // already on the server
            await ThrowIfFailedAsync(start, "start the upload");
            string uploadId;
            using (JsonDocument doc = JsonDocument.Parse(await start.Content.ReadAsStringAsync(ct)))
            {
                    uploadId = doc.RootElement.GetProperty("upload_id").GetString() ?? throw new RommApiException("The server did not start the upload.");
            }

            try
            {
                await using (FileStream file = File.OpenRead(filePath))
                {
                    byte[] buffer = new byte[chunkSize];
                    long sent = 0;
                    for (int i = 0; i < chunks; i++)
                    {
                        int count = (int)Math.Min(chunkSize, total - sent);
                        await file.ReadExactlyAsync(buffer.AsMemory(0, count), ct);
                        int index = i;
                        using (HttpResponseMessage put = await SendRawAsync(() =>
                        {
                            HttpRequestMessage req = new(HttpMethod.Put, $"{_baseUrl}/api/roms/upload/{uploadId}") { Content = new ByteArrayContent(buffer, 0, count) };
                            req.Headers.Authorization = auth;
                            req.Headers.Add("x-chunk-index", index.ToString());
                            return req;
                        }, ct))
                        {
                            await ThrowIfFailedAsync(put, "upload the file");
                            sent += count;
                            progress?.Report((sent, total));
                        }
                    }
                    using (HttpResponseMessage done = await SendRawAsync(() =>
                    {
                        HttpRequestMessage req = new(HttpMethod.Post, $"{_baseUrl}/api/roms/upload/{uploadId}/complete");
                        req.Headers.Authorization = auth;
                        return req;
                    }, ct))
                    {
                        if (done.StatusCode != HttpStatusCode.Conflict) await ThrowIfFailedAsync(done, "finish the upload");
                    }
                }
            }
            catch
            {
                try   // free the server's partly received copy
                {
                    using (HttpResponseMessage cancel = await SendRawAsync(() =>
                    {
                        HttpRequestMessage req = new(HttpMethod.Post, $"{_baseUrl}/api/roms/upload/{uploadId}/cancel");
                        req.Headers.Authorization = auth;
                        return req;
                    }, CancellationToken.None))
                    {
                    }
                }
                catch (RommApiException) { }
                throw;
            }
        }
    }

    private const int UploadChunkBytes = 4 * 1024 * 1024;

    /// <summary>Turns a refusal into a message that says why, using the server's own explanation when it gives one.</summary>
    private static async Task ThrowIfFailedAsync(HttpResponseMessage resp, string what)
    {
        if (resp.IsSuccessStatusCode) return;
        string? detail = null;
        try
        {
            using (JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync()))
            {
                if (doc.RootElement.TryGetProperty("detail", out JsonElement d) && d.ValueKind == JsonValueKind.String) detail = d.GetString();
            }
        }
        catch (JsonException) { }
        string reason = resp.StatusCode == HttpStatusCode.Forbidden
            ? "your RomM account or API key isn't allowed to add files"
            : detail ?? $"{(int)resp.StatusCode} {resp.ReasonPhrase}";
        throw new RommApiException($"The server would not {what}: {reason}.", resp.StatusCode);
    }

    /// <summary>The player's saves for one game.</summary>
    public Task<List<RommSave>> GetSavesAsync(int romId, CancellationToken ct = default) =>
        GetJsonAsync<List<RommSave>>($"/api/saves?rom_id={romId}", ct);

    /// <summary>Uploads a save as a new one. With <paramref name="overwrite"/> it replaces the server's save in that slot.</summary>
    public Task<RommSave> UploadSaveAsync(int romId, string slot, string emulator, string? deviceId, string hash, string filePath, string serverName, bool overwrite, CancellationToken ct = default)
    {
        string q = $"/api/saves?rom_id={romId}&slot={Uri.EscapeDataString(slot)}&emulator={Uri.EscapeDataString(emulator)}&content_hash={hash}&overwrite={(overwrite ? "true" : "false")}"
                + (deviceId is null ? "" : "&device_id=" + Uri.EscapeDataString(deviceId));
        return SendJsonAsync<RommSave>(HttpMethod.Post, q, () => FileForm("saveFile", serverName, filePath), ct);
    }

    /// <summary>Replaces the contents of a save the server already has.</summary>
    public Task<RommSave> UpdateSaveAsync(int saveId, string deviceId, string hash, string filePath, string serverName, CancellationToken ct = default) =>
        SendJsonAsync<RommSave>(HttpMethod.Put, $"/api/saves/{saveId}?device_id={Uri.EscapeDataString(deviceId)}&content_hash={hash}", () => FileForm("saveFile", serverName, filePath), ct);

    public Task DownloadSaveAsync(int saveId, string? deviceId, string destination, CancellationToken ct = default) =>
        DownloadAsync($"/api/saves/{saveId}/content" + (deviceId is null ? "" : "?device_id=" + Uri.EscapeDataString(deviceId)), destination, null, ct);

    /// <summary>Tells the server this device now has that version of the save (feeds RomM's own sync view).</summary>
    public async Task ConfirmSaveDownloadedAsync(int saveId, string deviceId, string? hash, CancellationToken ct = default)
    {
        string json = CoreJson.Serialize(new SaveDownloadedBody { DeviceId = deviceId, ContentHash = hash });
        try { await SendJsonAsync<JsonElement>(HttpMethod.Post, $"/api/saves/{saveId}/downloaded", () => new StringContent(json, Encoding.UTF8, "application/json"), ct); }
        catch (RommApiException) { /* informational only */ }
    }

    /// <summary>Every save of the signed-in user (the server only lists a user's own).</summary>
    public Task<List<RommSave>> GetAllSavesAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<RommSave>>("/api/saves", ct);

    /// <summary>Every save state of the signed-in user.</summary>
    public Task<List<RommState>> GetAllStatesAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<RommState>>("/api/states", ct);

    public Task<List<RommState>> GetStatesAsync(int romId, CancellationToken ct = default) =>
        GetJsonAsync<List<RommState>>($"/api/states?rom_id={romId}", ct);

    public Task<RommState> UploadStateAsync(int romId, string emulator, string filePath, string serverName, CancellationToken ct = default) =>
        SendJsonAsync<RommState>(HttpMethod.Post, $"/api/states?rom_id={romId}&emulator={Uri.EscapeDataString(emulator)}", () => FileForm("stateFile", serverName, filePath), ct);

    public Task<RommState> UpdateStateAsync(int stateId, string filePath, string serverName, CancellationToken ct = default) =>
        SendJsonAsync<RommState>(HttpMethod.Put, $"/api/states/{stateId}", () => FileForm("stateFile", serverName, filePath), ct);

    /// <summary>Renames a state's file on the server (its picture follows). Fails with a conflict when another state of the game has the name.</summary>
    public Task<RommState> RenameStateAsync(int stateId, string fileName, CancellationToken ct = default)
    {
        string json = "{\"file_name\":\"" + System.Text.Json.JsonEncodedText.Encode(fileName) + "\"}";   // by hand: the AOT build serialises only the types it knows
        return SendJsonAsync<RommState>(HttpMethod.Put, $"/api/states/{stateId}/file-name", () => new StringContent(json, Encoding.UTF8, "application/json"), ct);
    }

    public Task DownloadStateAsync(int stateId, string destination, CancellationToken ct = default) =>
        DownloadAsync($"/api/states/{stateId}/content", destination, null, ct);

    // ---------------- home page data ----------------

    public Task<List<RommCollection>> GetCollectionsAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<RommCollection>>("/api/collections", ct);

    public Task<List<RommCollection>> GetSmartCollectionsAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<RommCollection>>("/api/collections/smart", ct);

    /// <summary>The automatic collections of one kind (see <see cref="CollectionKind.Virtual"/>).</summary>
    public Task<List<RommCollection>> GetVirtualCollectionsAsync(string type, CancellationToken ct = default) =>
        GetJsonAsync<List<RommCollection>>($"/api/collections/virtual?type={Uri.EscapeDataString(type)}&limit=1000", ct);

    public Task<RommStats> GetStatsAsync(CancellationToken ct = default) =>
        GetJsonAsync<RommStats>("/api/stats?include_platform_stats=false", ct);

    public Task<List<RommRecommendation>> GetRecommendationsAsync(int limit = 24, CancellationToken ct = default) =>
        GetJsonAsync<List<RommRecommendation>>($"/api/recommendations?limit={limit}", ct);

    /// <summary>The username of the account this login or API key belongs to, or null if the server won't say.</summary>
    public async Task<string?> GetCurrentUsernameAsync(CancellationToken ct = default)
    {
        try
        {
            JsonElement el = await GetJsonAsync<JsonElement>("/api/users/me", ct);
            return el.ValueKind == JsonValueKind.Object && el.TryGetProperty("username", out JsonElement u) ? u.GetString() : null;
        }
        catch (RommApiException) { return null; }
    }

    /// <summary>Who the server says is signed in: name and where the profile picture is kept. Null if it won't say.</summary>
    public async Task<UserProfile?> GetCurrentUserAsync(CancellationToken ct = default)
    {
        try
        {
            JsonElement el = await GetJsonAsync<JsonElement>("/api/users/me", ct);
            if (el.ValueKind != JsonValueKind.Object) return null;
            return new UserProfile(
                el.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : 0,
                el.TryGetProperty("username", out JsonElement u) ? u.GetString() ?? "" : "",
                el.TryGetProperty("avatar_path", out JsonElement a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null);
        }
        catch (RommApiException) { return null; }
    }

    /// <summary>
    /// Saves the user's profile picture to <paramref name="destination"/>. Returns false when the user has none (or it could not be
    /// fetched). The picture is looked for where RomM's own pages serve it, then at the user avatar endpoint.
    /// </summary>
    public async Task<bool> DownloadAvatarAsync(UserProfile profile, string destination, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(profile.AvatarPath)) return false;
        List<string> candidates = new() { "/assets/romm/assets/" + profile.AvatarPath!.TrimStart('/') };
        if (profile.Id > 0) candidates.Add($"/api/users/{profile.Id}/avatar");
        foreach (string path in candidates)
        {
            try
            {
                await DownloadAsync(path, destination, null, ct);
                if (File.Exists(destination) && new FileInfo(destination).Length > 0) return true;
            }
            catch (RommApiException) { /* try the next place */ }
        }
        return false;
    }

    /// <summary>The device with this id if it is yours, otherwise null (deleted, or registered by another user).</summary>
    public async Task<bool> DeviceExistsAsync(string deviceId, CancellationToken ct = default)
    {
        await EnsureAuthenticatedAsync(ct);
        string path = "/api/devices/" + Uri.EscapeDataString(deviceId);
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Get, _baseUrl + path), ct))
        {
            if (resp.IsSuccessStatusCode) return true;
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return false;
            throw new RommApiException($"GET {path} failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
        }
    }

    /// <summary>Registers this computer under the logged-in user and returns the server's device id.</summary>
    public async Task<string> RegisterDeviceAsync(DeviceRegistration device, CancellationToken ct = default)
    {
        await EnsureAuthenticatedAsync(ct);
        string json = CoreJson.Serialize(device);
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/api/devices")
            { Content = new StringContent(json, Encoding.UTF8, "application/json") }, ct))
        {
            if (!resp.IsSuccessStatusCode)
                throw new RommApiException($"POST /api/devices failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
            using (JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct)))
            {
                return doc.RootElement.GetProperty("device_id").GetString() ?? throw new RommApiException("The server did not return a device id.");
            }
        }
    }

    /// <summary>Every play session recorded on the server (all devices).</summary>
    public Task<List<PlaySessionRecord>> GetPlaySessionsAsync(CancellationToken ct = default) =>
        GetJsonAsync<List<PlaySessionRecord>>("/api/play-sessions?limit=10000", ct);

    /// <summary>Sends finished play sessions. Sessions the server already has are reported as skipped, not duplicated.</summary>
    public async Task<PlaySessionIngestResponse> IngestPlaySessionsAsync(PlaySessionIngestPayload payload, CancellationToken ct = default)
    {
        await EnsureAuthenticatedAsync(ct);
        string json = CoreJson.Serialize(payload);
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/api/play-sessions")
            { Content = new StringContent(json, Encoding.UTF8, "application/json") }, ct))
        {
            if (!resp.IsSuccessStatusCode)
                throw new RommApiException($"POST /api/play-sessions failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
            await using (Stream s = await resp.Content.ReadAsStreamAsync(ct))
            {
                return (await CoreJson.DeserializeAsync<PlaySessionIngestResponse>(s, ct)) ?? new();
            }
        }
    }

    /// <summary>Saves your status, completion, rating, difficulty and backlog flags for a game; returns the stored record.</summary>
    public async Task<RommRomUser?> UpdateRomPropsAsync(int romId, RomUserWrite data, bool updateLastPlayed, CancellationToken ct = default)
    {
        await EnsureAuthenticatedAsync(ct);
        string json = CoreJson.Serialize(data);
        string path = $"/api/roms/{romId}/props" + (updateLastPlayed ? "?update_last_played=true" : "");
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Put, _baseUrl + path)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") }, ct))
        {
            if (!resp.IsSuccessStatusCode)
                throw new RommApiException($"PUT {path} failed: {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
            string body = await resp.Content.ReadAsStringAsync(ct);
            try { return CoreJson.Deserialize<RommRomUser>(body); }
            catch (JsonException) { return null; }
        }
    }

    /// <summary>Full details for one game, including its file list (the list endpoint omits files).</summary>
    public Task<RommRom> GetRomAsync(int romId, CancellationToken ct = default) =>
        GetJsonAsync<RommRom>($"/api/roms/{romId}", ct);

    /// <summary>
    /// Opens a server path for reading, optionally a byte range, with the response headers read but the body not yet
    /// consumed. Used by the local streaming proxy. The caller disposes the response.
    /// </summary>
    public async Task<HttpResponseMessage> OpenAsync(string path, string? rangeHeader, bool headOnly, CancellationToken ct)
    {
        await EnsureAuthenticatedAsync(ct);
        return await SendRawAsync(() =>
        {
            HttpRequestMessage req = new(headOnly ? HttpMethod.Head : HttpMethod.Get, _baseUrl + path);
            if (!string.IsNullOrEmpty(rangeHeader)) req.Headers.TryAddWithoutValidation("Range", rangeHeader);
            return req;
        }, ct, HttpCompletionOption.ResponseHeadersRead);
    }

    public string FirmwareContentPath(RommFirmware fw) =>
        $"/api/firmware/{fw.Id}/content/{Uri.EscapeDataString(fw.FileName)}";

    /// <summary>Resolve a server-relative resource (cover art etc.) to an absolute URL.</summary>
    public string ResolveAsset(string pathOrUrl)
    {
        if (pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return pathOrUrl;
        // Servers return either a full "/assets/romm/resources/..." path or a bare resource-relative one.
        string path = pathOrUrl.StartsWith("/assets/", StringComparison.Ordinal)
            ? pathOrUrl
            : "/assets/romm/resources/" + pathOrUrl.TrimStart('/');
        return _baseUrl + path.Replace(" ", "%20");
    }

    /// <summary>Streams a server path to <paramref name="destination"/> with progress.</summary>
    public async Task DownloadAsync(string pathOrUrl, string destination, IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        await EnsureAuthenticatedAsync(ct);
        string url = pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? pathOrUrl : _baseUrl + pathOrUrl;
        using (HttpResponseMessage resp = await SendRawAsync(() => new HttpRequestMessage(HttpMethod.Get, url), ct, HttpCompletionOption.ResponseHeadersRead))
        {
            if (!resp.IsSuccessStatusCode)
                throw new RommApiException($"Download failed: {(int)resp.StatusCode} {resp.ReasonPhrase} ({pathOrUrl})", resp.StatusCode);
            await HttpDownload.CopyToFileAsync(resp, destination, progress, ct);
        }
    }

    public void Dispose() { _http.Dispose(); _authLock.Dispose(); }
}

/// <summary>The signed-in user as the server describes them.</summary>
public sealed record UserProfile(int Id, string Username, string? AvatarPath);

public static class HttpDownload
{
    /// <summary>Writes to destination + ".part" then atomically renames, so partial files are never mistaken for cache hits.</summary>
    public static async Task CopyToFileAsync(HttpResponseMessage resp, string destination,
        IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string part = destination + ".part";
        long? total = resp.Content.Headers.ContentLength;
        try
        {
            await using (Stream src = await resp.Content.ReadAsStreamAsync(ct))
            {
                await using (FileStream dst = new(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buf = new byte[81920];
                    long done = 0; int n; long last = Environment.TickCount64;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        await dst.WriteAsync(buf.AsMemory(0, n), ct);
                        done += n;
                        if (Environment.TickCount64 - last > 100) { progress?.Report((done, total)); last = Environment.TickCount64; }
                    }
                    progress?.Report((done, total));
                }
            }
            File.Move(part, destination, overwrite: true);
        }
        catch { try { File.Delete(part); } catch { } throw; }
    }
}
