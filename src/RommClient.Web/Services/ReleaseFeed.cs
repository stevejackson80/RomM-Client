using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace RommClient.Web.Services;

/// <summary>A file a release offers for download.</summary>
public sealed record ReleaseFile(string Name, string Url, long Size);

/// <summary>The newest release of the app and the files to download it.</summary>
public sealed record LatestRelease(string Version, string Title, DateTimeOffset Published, bool Prerelease, string Url, ReleaseFile? Windows, ReleaseFile? Linux);

/// <summary>
/// Reads the list of releases the app itself reads to look for updates (a plain file in the public releases repository), so the
/// download page always shows the newest version. Cached for a few minutes; if the list can't be read the page just links to GitHub.
/// </summary>
public sealed class ReleaseFeed(HttpClient http, IMemoryCache cache, ILogger<ReleaseFeed> logger)
{
    public const string Repository = "stevejackson80/RomM-Client-Releases";
    public static string ListUrl => $"https://raw.githubusercontent.com/{Repository}/main/releases.json";
    public static string ReleasesPage => $"https://github.com/{Repository}/releases";

    public async Task<LatestRelease?> GetLatestAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(nameof(LatestRelease), out LatestRelease? known)) return known;
        LatestRelease? latest = null;
        try
        {
            latest = Parse(await http.GetStringAsync(ListUrl, ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Could not read the release list: {Message}", ex.Message);
        }
        // A failure is remembered briefly too, so a slow or missing list does not slow every page view.
        cache.Set(nameof(LatestRelease), latest, latest is null ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(10));
        return latest;
    }

    /// <summary>The newest published release in the list (the list is newest first), with its Windows and Linux files.</summary>
    internal static LatestRelease? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = Str(r, "tag_name");
            if (tag is null) continue;

            ReleaseFile? windows = null, linux = null;
            if (r.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
                foreach (var a in assets.EnumerateArray())
                {
                    var name = Str(a, "name");
                    var url = Str(a, "browser_download_url");
                    if (name is null || url is null) continue;
                    var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                    if (name.StartsWith("RommClient-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) windows = new(name, url, size);
                    else if (name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)) linux = new(name, url, size);
                }
            if (windows is null && linux is null) continue;

            var published = r.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(p.GetString(), out var when) ? when : default;
            return new LatestRelease(tag.TrimStart('v'), Str(r, "name") ?? "RomM Client " + tag, published,
                r.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True, $"{ReleasesPage}/tag/{tag}", windows, linux);
        }
        return null;
    }

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
