using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Updates;

/// <summary>
/// Looks for a newer version of the app among the releases of its own public repository. Only the version, notes and
/// download links are read; nothing about the user is sent.
/// </summary>
public static class UpdateService
{
    public const string ReleasesRepo = "stevejackson80/RomM-Client";

    /// <summary>The version this program was built as, without the build's commit suffix ("0.3.0+abc123" is 0.3.0).</summary>
    public static string CurrentVersion
    {
        get
        {
            Assembly asm = typeof(UpdateService).Assembly;
            AssemblyInformationalVersionAttribute? info = (System.Reflection.AssemblyInformationalVersionAttribute?)Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute));
            return AppVersion.Parse(info?.InformationalVersion)?.ToString() ?? asm.GetName().Version?.ToString(3) ?? "0.0.0";
        }
    }

    /// <summary>The file in a release that suits this computer: the Windows installer or the Linux AppImage.</summary>
    internal static bool IsPackageFor(bool linux, string assetName) => linux
        ? assetName.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)
        : Regex.IsMatch(assetName, @"^RommClient-Setup-.*\.exe$", RegexOptions.IgnoreCase);

    /// <summary>
    /// Picks the newest published release that is newer than <paramref name="current"/> and has a package for this system and
    /// checksums to check it against, both among that release's downloads here.
    /// A release is created before its installers are built, and gets its checksums last.
    /// </summary>
    public static UpdateInfo? Newest(string json, string current, bool linux)
    {
        AppVersion? now = AppVersion.Parse(current);
        if (now is null) return null;
        using (JsonDocument doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

            UpdateInfo? best = null; AppVersion? bestVersion = null;
            foreach (JsonElement r in doc.RootElement.EnumerateArray())
            {
                if (Bool(r, "draft")) continue;
                string? tag = Str(r, "tag_name");
                AppVersion? version = AppVersion.Parse(tag);
                if (version is null || version <= now || (bestVersion is not null && version <= bestVersion)) continue;

                string? assetName = null, assetUrl = null, sums = null; long size = 0;
                if (r.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement a in assets.EnumerateArray())
                    {
                        string? name = Str(a, "name");
                        string? url = Str(a, "browser_download_url");
                        if (name is null || url is null || !IsDownloadOf(tag, name, url)) continue;
                        if (IsPackageFor(linux, name)) { assetName = name; assetUrl = url; size = a.TryGetProperty("size", out JsonElement s) && s.TryGetInt64(out long n) ? n : 0; }
                        else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sums = url;
                    }
                if (assetName is null || assetUrl is null || sums is null) continue;

                bestVersion = version;
                best = new(version.ToString(), Str(r, "name") is { Length: > 0 } title ? title : "RomM Client " + tag, Str(r, "body") ?? "",
                    r.TryGetProperty("published_at", out JsonElement p) && p.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(p.GetString(), out DateTimeOffset when) ? when : default,
                    Bool(r, "prerelease"), assetName, assetUrl, size, sums);
            }
            return best;
        }
    }

    /// <summary>
    /// Whether an address is exactly where this repository serves that file of that release. The list is a file on a branch and
    /// the checksums are found through it too, so without this a changed list could have the app run a file from anywhere, or an
    /// old release presented as a new one. The whole address is compared, so there is nothing in it to interpret.
    /// </summary>
    private static bool IsDownloadOf(string? tag, string name, string url) =>
        IsPlain(tag) && IsPlain(name) && url == $"https://github.com/{ReleasesRepo}/releases/download/{tag}/{name}";

    /// <summary>
    /// Letters, digits, dots, dashes and underscores: nothing an address would treat specially. The release workflow refuses a
    /// version tag outside letters, digits, dots and dashes, so a release is never silently left out.
    /// </summary>
    private static bool IsPlain(string? text) => !string.IsNullOrEmpty(text) && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Where the Update list workflow keeps the list of recent releases (in the same shape GitHub's API gives them): a plain file on
    /// a branch of its own. Reading it costs nothing against GitHub's API limit (60 an hour per address when not signed in,
    /// which every other program on the same connection shares, and which a "not modified" answer still counts against).
    /// </summary>
    public static string ListUrl => $"https://raw.githubusercontent.com/{ReleasesRepo}/release-list/releases.json";

    /// <summary>GitHub's own list of the repository's releases: the fallback when the file isn't there.</summary>
    public static string ApiUrl => $"https://api.github.com/repos/{ReleasesRepo}/releases?per_page=20";

    /// <summary>
    /// Asks for the newest release. Null = already up to date. Throws <see cref="UpdateRateLimitedException"/> when GitHub is
    /// refusing requests from this address for now, and <see cref="HttpRequestException"/> when it can't be reached.
    /// </summary>
    public static async Task<UpdateInfo?> CheckAsync(HttpClient http, string current, bool linux, CancellationToken ct)
    {
        // The list the workflow keeps comes first. If it isn't there (or is unreadable) GitHub's API is asked instead.
        try
        {
            using (HttpResponseMessage file = await http.SendAsync(Request(ListUrl, current), ct))
            {
                if (file.IsSuccessStatusCode)
                {
                    string body = await file.Content.ReadAsStringAsync(ct);
                    if (body.TrimStart().StartsWith('[')) return Newest(body, current, linux);
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException) { /* try the API below */ }

        using (HttpResponseMessage resp = await http.SendAsync(Request(ApiUrl, current), ct))
        {
            if (RateLimitReset(resp) is { } limited) throw new UpdateRateLimitedException(limited.ResetsAt);
            resp.EnsureSuccessStatusCode();
            return Newest(await resp.Content.ReadAsStringAsync(ct), current, linux);
        }
    }

    private static HttpRequestMessage Request(string url, string current)
    {
        HttpRequestMessage req = new(HttpMethod.Get, url);
        req.Headers.UserAgent.Add(new ProductInfoHeaderValue("RomM-Client", current));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return req;
    }

    /// <summary>When GitHub answered "too many requests" (HTTP 429, or 403 with none left), when it will answer again if it says.</summary>
    internal static (DateTimeOffset? ResetsAt, bool Limited)? RateLimitReset(HttpResponseMessage resp)
    {
        bool tooMany = resp.StatusCode == System.Net.HttpStatusCode.TooManyRequests;
        bool noneLeft = resp.StatusCode == System.Net.HttpStatusCode.Forbidden &&
                       resp.Headers.TryGetValues("X-RateLimit-Remaining", out IEnumerable<string>? left) && left.FirstOrDefault() == "0";
        if (!tooMany && !noneLeft) return null;

        DateTimeOffset? resets = null;
        if (resp.Headers.TryGetValues("X-RateLimit-Reset", out IEnumerable<string>? reset) && long.TryParse(reset.FirstOrDefault(), out long epoch))
            resets = DateTimeOffset.FromUnixTimeSeconds(epoch);
        else if (resp.Headers.RetryAfter?.Delta is { } wait)
            resets = DateTimeOffset.UtcNow + wait;
        return (resets, true);
    }
}
