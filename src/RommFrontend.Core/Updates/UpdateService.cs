using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Updates;

/// <summary>A newer version found in the public releases repository, with the file to download for this computer.</summary>
public sealed record UpdateInfo(string Version, string Name, string Notes, DateTimeOffset Published, bool Prerelease,
    string AssetName, string AssetUrl, long Size, string? ChecksumsUrl);

/// <summary>A version number such as 0.4.0 or 1.0.0-beta.1, ordered the way semantic versions are (a release is newer than its own pre-releases).</summary>
public sealed record AppVersion(int Major, int Minor, int Patch, string Suffix) : IComparable<AppVersion>
{
    private static readonly Regex Pattern = new(@"^v?(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.\-]+))?(?:\+.*)?$", RegexOptions.Compiled);

    public static AppVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        Match m = Pattern.Match(text.Trim());
        if (!m.Success) return null;
        return new(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0, m.Groups[4].Value);
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;
        if (Suffix == other.Suffix) return 0;
        if (Suffix.Length == 0) return 1;           // 1.0.0 is newer than 1.0.0-beta
        if (other.Suffix.Length == 0) return -1;
        return ComparePrerelease(Suffix, other.Suffix);
    }

    private static int ComparePrerelease(string a, string b)
    {
        string[] x = a.Split('.'); string[] y = b.Split('.');
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            bool xn = int.TryParse(x[i], out int xi); bool yn = int.TryParse(y[i], out int yi);
            int c = xn && yn ? xi.CompareTo(yi) : xn ? -1 : yn ? 1 : string.CompareOrdinal(x[i], y[i]);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }

    public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
    public static bool operator >=(AppVersion a, AppVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(AppVersion a, AppVersion b) => a.CompareTo(b) <= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Suffix.Length > 0 ? "-" + Suffix : "");
}

/// <summary>
/// Looks for a newer version of the app in the public releases repository (the app's own repository is private, so
/// it cannot be asked without a login). Only the version, notes and download links are read; nothing about the user is sent.
/// </summary>
public static class UpdateService
{
    public const string ReleasesRepo = "stevejackson80/RomM-Client-Releases";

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

    /// <summary>Picks the newest published release that is newer than <paramref name="current"/> and has a package for this system.</summary>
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
                        if (name is null || url is null) continue;
                        if (IsPackageFor(linux, name)) { assetName = name; assetUrl = url; size = a.TryGetProperty("size", out JsonElement s) && s.TryGetInt64(out long n) ? n : 0; }
                        else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sums = url;
                    }
                if (assetName is null || assetUrl is null) continue;

                bestVersion = version;
                best = new(version.ToString(), Str(r, "name") is { Length: > 0 } title ? title : "RomM Client " + tag, Str(r, "body") ?? "",
                    r.TryGetProperty("published_at", out JsonElement p) && p.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(p.GetString(), out DateTimeOffset when) ? when : default,
                    Bool(r, "prerelease"), assetName, assetUrl, size, sums);
            }
            return best;
        }
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Where the release workflow keeps the list of recent releases (in the same shape GitHub's API gives them): a plain file in
    /// the releases repository. Reading it costs nothing against GitHub's API limit (60 an hour per address when not signed in,
    /// which every other program on the same connection shares, and which a "not modified" answer still counts against).
    /// </summary>
    public static string ListUrl => $"https://raw.githubusercontent.com/{ReleasesRepo}/main/releases.json";

    /// <summary>GitHub's own list of the repository's releases: the fallback when the file isn't there.</summary>
    public static string ApiUrl => $"https://api.github.com/repos/{ReleasesRepo}/releases?per_page=20";

    /// <summary>
    /// Asks the releases repository. Null = already up to date. Throws <see cref="UpdateRateLimitedException"/> when GitHub is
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

/// <summary>GitHub is refusing requests from this address for now (its limit for programs that aren't signed in was used up).</summary>
public sealed class UpdateRateLimitedException(DateTimeOffset? resetsAt) : Exception("GitHub is limiting update checks from this network for now.")
{
    /// <summary>When the limit starts again, if GitHub said.</summary>
    public DateTimeOffset? ResetsAt { get; } = resetsAt;
}

/// <summary>When an update is offered on its own (at start-up); asking for one by hand always shows it.</summary>
public static class UpdatePolicy
{
    /// <summary>How long "remind me later" stays quiet: the next offer comes at a start-up at least this long after.</summary>
    public static readonly TimeSpan RemindDelay = TimeSpan.FromHours(6);

    public static bool ShouldOffer(AppSettings settings, UpdateInfo update, DateTimeOffset now, bool askedByUser)
    {
        if (askedByUser) return true;
        if (string.Equals(settings.IgnoredUpdateVersion, update.Version, StringComparison.OrdinalIgnoreCase)) return false;
        return settings.UpdateRemindAfter is not { } after || now >= after;
    }

    public static void RemindLater(AppSettings settings, DateTimeOffset now) => settings.UpdateRemindAfter = now + RemindDelay;

    public static void Ignore(AppSettings settings, UpdateInfo update) => settings.IgnoredUpdateVersion = update.Version;
}
