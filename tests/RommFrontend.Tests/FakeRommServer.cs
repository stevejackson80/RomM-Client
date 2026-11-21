using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace RommFrontend.Tests;

/// <summary>Minimal in-process stand-in for a RomM server (token auth, platforms, paged roms, content, firmware).</summary>
public sealed class FakeRommServer : IDisposable
{
    private HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    public string Url { get; }
    public int ContentRequests;
    public int FirmwareRequests;
    public int WholeFolderRequests;   // content requests that did not restrict file_ids for the folder game
    public int SoundtrackRangeRequests;
    public static readonly byte[] SoundtrackBytes = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();

    public const string Token = "tok123";
    /// <summary>When set, every token is refused with 401 until a new one is asked for (an access token that has run out).</summary>
    public bool TokensExpired;
    public int TokenRequests;
    public void ExpireTokens() => TokensExpired = true;
    /// <summary>The token handed out when a sign-in also asks for permission to add files (roms.write).</summary>
    public const string WriteToken = "wtok456";
    /// <summary>The token handed out to a sign-in that did not ask for collections.read when <see cref="CollectionsNeedScope"/> is on.</summary>
    public const string LimitedToken = "tokNoCollections";
    public bool DenyWriteScope;   // the account may not add files: asking for roms.write is refused

    /// <summary>Files added to a game's folder through the chunked upload endpoints.</summary>
    public readonly List<(int RomId, int PlatformId, string Folder, string Name, byte[] Bytes)> Uploaded = [];
    public int UploadChunks;
    private readonly Dictionary<string, (int RomId, int PlatformId, string Folder, string Name, long Total, int Chunks, SortedDictionary<int, byte[]> Parts)> _uploads = new();

    // ---- stats ----
    /// <summary>Play sessions the server holds. Seeded with two sessions on Road Rash and one not tied to a game.</summary>
    public readonly List<(int? RomId, DateTime Start, DateTime End, long Ms)> Sessions = new()
    {
        (170, new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 1, 10, 30, 0, DateTimeKind.Utc), 1_800_000),
        (170, new DateTime(2026, 1, 2, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 2, 10, 15, 0, DateTimeKind.Utc), 900_000),
        (null, new DateTime(2026, 1, 3, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 3, 11, 0, 0, DateTimeKind.Utc), 3_600_000),
    };
    public string? LastIngestDeviceId;
    public readonly List<string> Devices = new();        // device ids registered for the logged-in user
    public string? LastDeviceBody;
    public int DeviceRegistrations;

    // ---- saves and states ----
    public sealed class StoredAsset
    {
        public int Id; public int RomId; public string FileName = ""; public string? Slot; public string? Emulator; public byte[] Bytes = [];
        public DateTime Updated; public string? Device;
        public string Hash => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(Bytes)).ToLowerInvariant();
    }
    public readonly List<StoredAsset> Saves = new();
    public readonly List<StoredAsset> States = new();
    public int SaveUploads, SaveUpdates, SaveDownloads, StateUploads, StateUpdates, StateDownloads, StateRenames;
    public string? LastSaveQuery;
    private int _nextAssetId = 100;
    private DateTime _clock = new(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);
    private DateTime Tick() => _clock = _clock.AddMinutes(5);
    public string? LastPropsBody;
    public string? LastPropsQuery;
    public int? LastPropsRomId;
    public bool StatsUnavailable;
    public bool CollectionsNeedScope;   // as a real RomM: a token only reads collections if the sign-in asked for collections.read (otherwise 403)
    public bool RejectCollectionsScope;   // an older server that does not know collections.read: a sign-in that asks for it is refused
    public bool MalformedFranchises;   // the automatic franchise collections answer with an object instead of a list
    public bool FranchisesUnavailable;   // the automatic franchise collections fail, to test a half-failed refresh // simulates an old server / missing scope: stats endpoints answer 403
    private readonly object _statsGate = new();

    public FakeRommServer()
    {
        // Ask the system for a free port; another test (or program) can still grab it before we listen, so try again if so.
        for (var attempt = 0; ; attempt++)
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            Url = $"http://localhost:{port}";
            _listener = new HttpListener();
            _listener.Prefixes.Add(Url + "/");
            try { _listener.Start(); break; }
            catch (HttpListenerException) when (attempt < 20) { _listener.Close(); }
        }
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            _ = Task.Run(() => Handle(ctx));
        }
    }

    private static byte[] MultiFileZip(bool evil = false)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Add(string n, string c) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(c); }
            Add("Game/game.bin", "BINDATA");
            Add("Game/game.cue", "FILE \"game.bin\" BINARY");
            if (evil) Add("../escape.txt", "x");
        }
        return ms.ToArray();
    }

    private void HandleUpload(HttpListenerContext ctx, string path, bool mayWrite)
    {
        var res = ctx.Response;
        if (!mayWrite) { res.StatusCode = 403; return; }
        var parts = path.Trim('/').Split('/');   // api, roms, upload, [start | id], [complete | cancel]
        if (parts.Length == 4 && parts[3] == "start")
        {
            using var doc = JsonDocument.Parse(new StreamReader(ctx.Request.InputStream).ReadToEnd());
            var name = doc.RootElement.GetProperty("filename").GetString()!;
            var folder = doc.RootElement.GetProperty("folder").GetString()!;
            var romId = doc.RootElement.GetProperty("rom_id").GetInt32();
            if (Uploaded.Any(u => u.RomId == romId && u.Folder == folder && u.Name == name)) { res.StatusCode = 409; return; }
            var total = long.Parse(ctx.Request.Headers["x-upload-total-size"]!);
            var chunks = int.Parse(ctx.Request.Headers["x-upload-total-chunks"]!);
            var id = Guid.NewGuid().ToString("N");
            _uploads[id] = (romId, int.Parse(ctx.Request.Headers["x-upload-platform"]!), folder, name, total, chunks, new());
            res.StatusCode = 201;
            res.ContentType = "application/json";
            res.OutputStream.Write(JsonSerializer.SerializeToUtf8Bytes(new { upload_id = id }));
        }
        else if (parts.Length == 4 && ctx.Request.HttpMethod == "PUT" && _uploads.TryGetValue(parts[3], out var up))
        {
            var index = int.Parse(ctx.Request.Headers["x-chunk-index"]!);
            using var ms = new MemoryStream();
            ctx.Request.InputStream.CopyTo(ms);
            var size = (up.Total + up.Chunks - 1) / up.Chunks;                      // RomM's rule: equal chunks, a shorter last one
            var expected = index < up.Chunks - 1 ? size : up.Total - size * (up.Chunks - 1);
            if (ms.Length != expected) { res.StatusCode = 400; return; }
            up.Parts[index] = ms.ToArray();
            Interlocked.Increment(ref UploadChunks);
            res.ContentType = "application/json";
            res.OutputStream.Write(JsonSerializer.SerializeToUtf8Bytes(new { received = up.Parts.Count, total = up.Chunks }));
        }
        else if (parts.Length == 5 && parts[4] == "complete" && _uploads.Remove(parts[3], out var done))
        {
            if (done.Parts.Count != done.Chunks) { res.StatusCode = 400; return; }
            Uploaded.Add((done.RomId, done.PlatformId, done.Folder, done.Name, done.Parts.Values.SelectMany(b => b).ToArray()));
            res.StatusCode = 201;
        }
        else if (parts.Length == 5 && parts[4] == "cancel") { _uploads.Remove(parts[3]); res.StatusCode = 204; }
        else res.StatusCode = 404;
    }

    private void Handle(HttpListenerContext ctx)
    {
        var path = ctx.Request.Url!.AbsolutePath;
        var res = ctx.Response;
        void Json(object o) { var b = JsonSerializer.SerializeToUtf8Bytes(o); res.ContentType = "application/json"; res.OutputStream.Write(b); }
        try
        {
            if (path == "/api/token")
            {
                var body = new StreamReader(ctx.Request.InputStream).ReadToEnd();
                TokenRequests++;
                TokensExpired = false;
                if (!body.Contains("username=u") || !body.Contains("password=p")) { res.StatusCode = 401; return; }
                if (body.Contains("roms.write"))
                {
                    if (DenyWriteScope) { res.StatusCode = 400; return; }
                    Json(new { access_token = WriteToken, token_type = "bearer" });
                    return;
                }
                var asksForCollections = body.Contains("collections.read");
                if (asksForCollections && RejectCollectionsScope) { res.StatusCode = 400; return; }
                Json(new { access_token = CollectionsNeedScope && !asksForCollections ? LimitedToken : Token, token_type = "bearer" });
                return;
            }
            var auth = ctx.Request.Headers["Authorization"];
            if (TokensExpired) { res.StatusCode = 401; return; }
            if (auth != "Bearer " + Token && auth != "Bearer " + WriteToken && auth != "Bearer " + LimitedToken) { res.StatusCode = 401; return; }
            if (path.StartsWith("/api/collections") && auth == "Bearer " + LimitedToken) { res.StatusCode = 403; return; }
            if (path.StartsWith("/api/roms/upload")) { HandleUpload(ctx, path, auth == "Bearer " + WriteToken); return; }

            if (path == "/api/platforms")
                Json(new object[]
                {
                    new { id = 1, slug = "psx", name = "PlayStation", display_name = "PlayStation", rom_count = 2,
                          firmware = new[] { new { id = 7, file_name = "scph5501.bin", file_size_bytes = 8L, platform_id = 1 } } },
                    new { id = 2, slug = "snes", name = "SNES", display_name = "Super Nintendo", rom_count = 1, firmware = Array.Empty<object>() },
                    new { id = 3, slug = "empty", name = "Empty", rom_count = 0, firmware = Array.Empty<object>() },
                });
            else if (path == "/api/roms")
            {
                var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url.Query);
                var offset = int.Parse(q["offset"] ?? "0"); var limit = int.Parse(q["limit"] ?? "50");
                var all = new object[]
                {
                    new { id = 10, created_at = "2026-03-01T10:00:00Z", platform_id = 1, platform_slug = "psx", name = "Multi Disc", fs_name = "Multi Disc", has_multiple_files = true,
                          files = new[] { new { id = 1, file_name = "game.bin" }, new { id = 2, file_name = "game.cue" } } },
                    new { id = 11, created_at = "2026-03-05T10:00:00Z", platform_id = 1, platform_slug = "psx", name = "Single", fs_name = "single.chd", has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 12, created_at = "2026-03-03T10:00:00Z", platform_id = 2, platform_slug = "snes", fs_name = "Zelda (U).sfc", has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 20, created_at = "2026-03-09T10:00:00Z", platform_id = 1, platform_slug = "psx", name = "Chakan", fs_name = "Chakan.SMD", fs_extension = "SMD", ss_id = 133, has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 21, created_at = "2026-03-09T10:00:00Z", platform_id = 1, platform_slug = "psx", name = "Chakan", fs_name = "Chakan.gs0", fs_extension = "gs0", ss_id = 133, has_multiple_files = false, files = Array.Empty<object>() },
                    new { id = 170, created_at = "2026-03-07T10:00:00Z", platform_id = 1, platform_slug = "psx", name = "Road Rash", fs_name = "Road Rash", has_multiple_files = false,
                          has_nested_single_file = true, has_soundtrack = true, files = Array.Empty<object>(),
                          rom_user = new { id = 5, last_played = "2026-01-02T10:15:00Z", backlogged = false, now_playing = true, hidden = false, is_main_sibling = false,
                                           rating = 8, difficulty = 3, completion = 40, status = "incomplete" } },
                };
                Json(new { items = all.Skip(offset).Take(limit), total = all.Length, limit, offset });
            }
            else if (path == "/api/devices" && ctx.Request.HttpMethod == "POST")
            {
                LastDeviceBody = new StreamReader(ctx.Request.InputStream).ReadToEnd();
                var id = "dev-" + (++DeviceRegistrations);
                Devices.Add(id);
                res.StatusCode = 201;
                Json(new { device_id = id, name = "x", created_at = "2026-01-01T00:00:00Z" });
            }
            else if (path.StartsWith("/api/devices/") && ctx.Request.HttpMethod == "GET")
            {
                if (Devices.Contains(path["/api/devices/".Length..])) Json(new { id = path["/api/devices/".Length..] });
                else res.StatusCode = 404;
            }
            else if (path.StartsWith("/api/saves") || path.StartsWith("/api/states")) HandleAssets(ctx, path, Json);
            else if (path == "/api/stats") Json(new { PLATFORMS = 3, ROMS = 6, SAVES = 2, STATES = 1, SCREENSHOTS = 0, TOTAL_FILESIZE_BYTES = 123456789L });
            else if (path == "/api/recommendations")
                Json(new object[]
                {
                    new { rom = new { id = 11 }, score = 0.9, reasons = new[] { new { facet = "genre", value = "RPG" } }, seed_rom_id = 10, seed_rom_name = "Multi Disc" },
                    new { rom = new { id = 999 }, score = 0.95, reasons = Array.Empty<object>(), seed_rom_id = (int?)null, seed_rom_name = (string?)null },   // a game this library does not have
                    new { rom = new { id = 12 }, score = 0.5, reasons = new[] { new { facet = "franchise", value = "Zelda" } }, seed_rom_id = (int?)null, seed_rom_name = (string?)null },
                });
            else if (path == "/api/collections")
                Json(new object[] { new { id = 1, name = "Favourites", description = "", rom_ids = new[] { 10, 11, 999 }, rom_count = 3, path_covers_small = Array.Empty<string>() } });
            else if (path == "/api/collections/smart") Json(Array.Empty<object>());
            else if (path == "/api/collections/virtual")
            {
                var type = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url!.Query)["type"];
                if (type == "franchise" && FranchisesUnavailable) { res.StatusCode = 500; return; }
                if (type == "franchise" && MalformedFranchises) { Json(new { items = Array.Empty<object>() }); return; }
                if (type == "genre")
                    Json(new object[]
                    {
                        new { id = "Z2VucmU6UGxhdGZvcm0=", name = "Platform", type = "genre", rom_ids = new[] { 12, 20, 21 }, rom_count = 3, path_covers_small = Array.Empty<string>() },
                        new { id = "Z2VucmU6RW1wdHk=", name = "Nothing here", type = "genre", rom_ids = new[] { 998 }, rom_count = 1, path_covers_small = Array.Empty<string>() },
                    });
                else if (type == "franchise")
                    Json(new object[] { new { id = "ZnI6U29uaWM=", name = "Sonic", type = "franchise", rom_ids = new[] { 170 }, rom_count = 1, path_covers_small = Array.Empty<string>() } });
                else Json(Array.Empty<object>());
            }
            else if (path == "/api/users/me") Json(new { id = 1, username = "ijacks", role = "admin" });
            else if (path == "/api/play-sessions") HandlePlaySessions(ctx, Json);
            else if (path.StartsWith("/api/roms/") && path.EndsWith("/props")) HandleProps(ctx, path, Json);
            else if (path == "/api/roms/170")
                Json(new { id = 170, platform_id = 1, platform_slug = "psx", name = "Road Rash", fs_name = "Road Rash", has_nested_single_file = true, has_soundtrack = true,
                           files = new object[]
                           {
                               new { id = 168, file_name = "Road Rash.SMD", file_size_bytes = 7, category = "game", is_top_level = true },
                               new { id = 221, file_name = "Road Rash.mp3", file_size_bytes = SoundtrackBytes.Length, category = "soundtrack", is_top_level = false },
                           } });
            else if (path.StartsWith("/api/roms/170/content/"))
                ServeFolderGame(ctx);
            else if (path.StartsWith("/api/roms/172/content/"))   // a game's downloadable content: each file answers with its id
            {
                Interlocked.Increment(ref ContentRequests);
                res.OutputStream.Write(Encoding.ASCII.GetBytes("DLC" + ctx.Request.QueryString["file_ids"]));
            }
            else if (path.StartsWith("/api/roms/10/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(MultiFileZip()); }
            else if (path.StartsWith("/api/roms/13/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(MultiFileZip(evil: true)); }
            else if (path.StartsWith("/api/roms/11/content/")) { Interlocked.Increment(ref ContentRequests); res.OutputStream.Write(Encoding.ASCII.GetBytes("CHDDATA")); }
            else if (path.StartsWith("/api/firmware/7/content/")) { Interlocked.Increment(ref FirmwareRequests); res.OutputStream.Write(Encoding.ASCII.GetBytes("BIOSDATA")); }
            else res.StatusCode = 404;
        }
        finally { res.Close(); }
    }

    private static byte[] ReadAll(Stream s) { using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray(); }

    /// <summary>Pulls the first file part out of a multipart/form-data body.</summary>
    private static (byte[] Bytes, string Name) FilePart(HttpListenerContext ctx)
    {
        var body = ReadAll(ctx.Request.InputStream);
        var ct = ctx.Request.ContentType ?? "";
        var boundary = "--" + ct[(ct.IndexOf("boundary=", StringComparison.Ordinal) + 9)..].Trim('"');
        var text = Encoding.Latin1.GetString(body);
        var start = text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
        var end = text.IndexOf("\r\n" + boundary, start, StringComparison.Ordinal);
        var header = text[..start];
        var fn = header.IndexOf("filename=", StringComparison.Ordinal);
        string name = "uploaded";
        if (fn >= 0)
        {
            var rest = header[(fn + 9)..];
            var quoted = rest.StartsWith('"');
            if (quoted) rest = rest[1..];
            var end2 = rest.IndexOfAny(quoted ? new[] { (char)34 } : new[] { (char)13, (char)10, (char)59 });
            name = end2 < 0 ? rest : rest[..end2];
        }
        return (body[start..end], name);
    }

    /// <summary>Like the real server: an upload's response carries the time to the microsecond, a later listing only to the second.</summary>
    private object Describe(StoredAsset a, bool isSave, bool listing = false)
    {
        var updated = listing ? new DateTime(a.Updated.Ticks - a.Updated.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc) : a.Updated.AddTicks(1234567);
        return isSave
            ? new { id = a.Id, rom_id = a.RomId, file_name = a.FileName, slot = a.Slot, emulator = a.Emulator, content_hash = a.Hash, file_size_bytes = a.Bytes.Length, updated_at = updated, origin_device_id = a.Device }
            : new { id = a.Id, rom_id = a.RomId, file_name = a.FileName, emulator = a.Emulator, core = (string?)null, file_size_bytes = a.Bytes.Length, updated_at = updated };
    }

    private void HandleAssets(HttpListenerContext ctx, string path, Action<object> json)
    {
        if (StatsUnavailable) { ctx.Response.StatusCode = 403; return; }
        var isSave = path.StartsWith("/api/saves");
        var store = isSave ? Saves : States;
        var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url!.Query);
        var parts = path.Trim('/').Split('/');   // api, saves, [id], [content|downloaded]
        lock (_statsGate)
        {
            if (parts.Length == 2 && ctx.Request.HttpMethod == "GET")
            {
                LastSaveQuery = ctx.Request.Url.Query;
                var rom = q["rom_id"] is { } id ? int.Parse(id) : (int?)null;   // no game given: all of the user's
                json(store.Where(a => rom is null || a.RomId == rom).Select(a => Describe(a, isSave, listing: true)).ToArray());
            }
            else if (parts.Length == 2 && ctx.Request.HttpMethod == "POST")
            {
                var (bytes, name) = FilePart(ctx);
                var rom = int.Parse(q["rom_id"]!);
                var slot = q["slot"];
                var emulator = q["emulator"];
                var existing = isSave ? store.FirstOrDefault(a => a.RomId == rom && a.Slot == slot && a.Emulator == emulator) : store.FirstOrDefault(a => a.RomId == rom && a.FileName == name);
                if (isSave && existing is not null && q["overwrite"] != "true") { ctx.Response.StatusCode = 409; return; }
                var a = existing ?? new StoredAsset { Id = _nextAssetId++, RomId = rom };
                a.FileName = name; a.Slot = slot; a.Emulator = q["emulator"]; a.Bytes = bytes; a.Updated = Tick(); a.Device = q["device_id"];
                if (existing is null) store.Add(a);
                if (isSave) SaveUploads++; else StateUploads++;
                json(Describe(a, isSave));
            }
            else if (parts.Length == 3 && parts[2] == "delete" && ctx.Request.HttpMethod == "POST")
            {
                using var doc = System.Text.Json.JsonDocument.Parse(new StreamReader(ctx.Request.InputStream).ReadToEnd());
                var ids = doc.RootElement.GetProperty(isSave ? "saves" : "states").EnumerateArray().Select(e => e.GetInt32()).ToList();
                store.RemoveAll(a => ids.Contains(a.Id));
                json(ids);
            }
            else if (parts.Length == 3 && ctx.Request.HttpMethod == "PUT")
            {
                var a = store.FirstOrDefault(x => x.Id == int.Parse(parts[2]));
                if (a is null) { ctx.Response.StatusCode = 404; return; }
                var (putBytes, putName) = FilePart(ctx); a.Bytes = putBytes; if (isSave) a.FileName = putName; a.Updated = Tick(); a.Device = q["device_id"];   // the real server keeps a state's own name
                if (isSave) SaveUpdates++; else StateUpdates++;
                json(Describe(a, isSave));
            }
            else if (parts.Length == 4 && parts[3] == "content")
            {
                var a = store.FirstOrDefault(x => x.Id == int.Parse(parts[2]));
                if (a is null) { ctx.Response.StatusCode = 404; return; }
                if (isSave) SaveDownloads++; else StateDownloads++;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.OutputStream.Write(a.Bytes);
            }
            else if (parts.Length == 4 && parts[3] == "file-name" && ctx.Request.HttpMethod == "PUT")
            {
                var a = store.FirstOrDefault(x => x.Id == int.Parse(parts[2]));
                if (a is null) { ctx.Response.StatusCode = 404; return; }
                using var doc = System.Text.Json.JsonDocument.Parse(new StreamReader(ctx.Request.InputStream).ReadToEnd());
                var newName = doc.RootElement.GetProperty("file_name").GetString()!;
                if (store.Any(x => x.Id != a.Id && x.RomId == a.RomId && string.Equals(x.FileName, newName, StringComparison.OrdinalIgnoreCase))) { ctx.Response.StatusCode = 409; return; }
                a.FileName = newName;
                StateRenames++;
                json(Describe(a, isSave));
            }
            else if (parts.Length == 4 && parts[3] == "downloaded") json(new { });
            else ctx.Response.StatusCode = 404;
        }
    }

    private void HandlePlaySessions(HttpListenerContext ctx, Action<object> json)
    {
        if (StatsUnavailable) { ctx.Response.StatusCode = 403; return; }
        lock (_statsGate)
        {
            if (ctx.Request.HttpMethod == "GET")
            {
                json(Sessions.Select((x, i) => new { id = i + 1, device_id = "d", rom_id = x.RomId, start_time = x.Start, end_time = x.End, duration_ms = x.Ms }).ToArray());
                return;
            }
            using var doc = JsonDocument.Parse(new StreamReader(ctx.Request.InputStream).ReadToEnd());
            LastIngestDeviceId = doc.RootElement.GetProperty("device_id").GetString();
            var results = new List<object>(); var created = 0; var skipped = 0; var index = 0;
            foreach (var el in doc.RootElement.GetProperty("sessions").EnumerateArray())
            {
                int? rom = el.TryGetProperty("rom_id", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : null;
                var start = el.GetProperty("start_time").GetDateTime().ToUniversalTime();
                var end = el.GetProperty("end_time").GetDateTime().ToUniversalTime();
                if (Sessions.Any(x => x.RomId == rom && x.Start == start)) { skipped++; results.Add(new { index, status = "duplicate", detail = (string?)null }); }
                else { Sessions.Add((rom, start, end, el.GetProperty("duration_ms").GetInt64())); created++; results.Add(new { index, status = "created", detail = (string?)null }); }
                index++;
            }
            json(new { results, created_count = created, skipped_count = skipped });
        }
    }

    private void HandleProps(HttpListenerContext ctx, string path, Action<object> json)
    {
        if (StatsUnavailable || ctx.Request.HttpMethod != "PUT") { ctx.Response.StatusCode = StatsUnavailable ? 403 : 405; return; }
        LastPropsRomId = int.Parse(path.Split('/')[3]);
        LastPropsQuery = ctx.Request.Url!.Query;
        LastPropsBody = new StreamReader(ctx.Request.InputStream).ReadToEnd();
        using var doc = JsonDocument.Parse(LastPropsBody);
        var e = doc.RootElement;
        json(new
        {
            id = 5, last_played = "2026-02-01T00:00:00Z",
            backlogged = e.GetProperty("backlogged").GetBoolean(), now_playing = e.GetProperty("now_playing").GetBoolean(),
            hidden = false, is_main_sibling = false,
            rating = e.GetProperty("rating").GetInt32(), difficulty = e.GetProperty("difficulty").GetInt32(),
            completion = e.GetProperty("completion").GetInt32(), status = e.GetProperty("status").GetString(),
        });
    }

    /// <summary>Folder game: file_ids=168 is the game, 221 is the soundtrack (range requests supported), none = whole-folder zip.</summary>
    private void ServeFolderGame(HttpListenerContext ctx)
    {
        var res = ctx.Response;
        var ids = ctx.Request.QueryString["file_ids"];
        if (ids == "168") { res.ContentType = "application/octet-stream"; res.OutputStream.Write(Encoding.ASCII.GetBytes("SMDDATA")); return; }
        if (ids == "221")
        {
            Interlocked.Increment(ref SoundtrackRangeRequests);
            var range = ctx.Request.Headers["Range"];
            int from = 0, to = SoundtrackBytes.Length - 1;
            if (range != null && range.StartsWith("bytes="))
            {
                var bits = range[6..].Split('-');
                from = int.Parse(bits[0]);
                if (bits.Length > 1 && bits[1].Length > 0) to = Math.Min(int.Parse(bits[1]), SoundtrackBytes.Length - 1);
                res.StatusCode = 206;
                res.AddHeader("Content-Range", $"bytes {from}-{to}/{SoundtrackBytes.Length}");
            }
            res.ContentType = "application/octet-stream";
            res.ContentLength64 = to - from + 1;
            if (ctx.Request.HttpMethod != "HEAD") res.OutputStream.Write(SoundtrackBytes, from, to - from + 1);
            return;
        }
        Interlocked.Increment(ref WholeFolderRequests);
        res.ContentType = "application/zip";
        res.OutputStream.Write(MultiFileZip());
    }

    public void Dispose() { _cts.Cancel(); _listener.Close(); }
}
