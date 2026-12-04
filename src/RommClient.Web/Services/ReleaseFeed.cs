using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace RommClient.Web.Services;

/// <summary>
/// Reads the list of releases the app itself reads to look for updates (a plain file on its own branch of the app's repository), so the
/// download page always shows what is newest. The newest is found by version number, not by its place in the list, and the answer is
/// kept for only a few minutes. If the list can't be read the last good answer is kept; with none, the page links to GitHub.
/// </summary>
public sealed class ReleaseFeed(HttpClient http, IMemoryCache cache, ILogger<ReleaseFeed> logger)
{
    public const string Repository = "stevejackson80/RomM-Client";
    public static string ListUrl => $"https://raw.githubusercontent.com/{Repository}/release-list/releases.json";
    public static string ReleasesPage => $"https://github.com/{Repository}/releases";

    /// <summary>How long an answer is kept. GitHub's own cache of the list file adds up to five minutes to this.</summary>
    internal static readonly TimeSpan Fresh = TimeSpan.FromMinutes(3);

    internal const string FreshKey = "downloads";
    private const string LastGoodKey = "downloads-last-good";

    public async Task<Downloads?> GetAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(FreshKey, out Downloads? known)) return known;

        Downloads? result;
        try
        {
            result = Parse(await http.GetStringAsync(ListUrl, ct));
            cache.Set(LastGoodKey, result);   // kept without an expiry, for when the list can't be read later
            cache.Set(FreshKey, result, Fresh);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Could not read the release list: {Message}", ex.Message);
            cache.TryGetValue(LastGoodKey, out result);
            cache.Set(FreshKey, result, TimeSpan.FromMinutes(1));   // try again soon, without asking on every page view
        }
        return result;
    }

    /// <summary>The newest normal release and the newest pre-release (if newer), judged by version number, from a list in any order.</summary>
    internal static Downloads? Parse(string json)
    {
        using (JsonDocument doc = JsonDocument.Parse(json))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;

            (ReleaseVersion Version, LatestRelease Release)? stable = null, preview = null;
            foreach (JsonElement r in doc.RootElement.EnumerateArray())
            {
                if (r.TryGetProperty("draft", out JsonElement draft) && draft.ValueKind == JsonValueKind.True) continue;
                string? tag = Str(r, "tag_name");
                if (ReleaseVersion.Parse(tag) is not { } version) continue;

                ReleaseFile? windows = null, linux = null;
                if (r.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement a in assets.EnumerateArray())
                    {
                        string? name = Str(a, "name");
                        string? url = Str(a, "browser_download_url");
                        if (name is null || url is null || !IsDownloadOf(tag!, name, url)) continue;
                        long size = a.TryGetProperty("size", out JsonElement s) && s.TryGetInt64(out long n) ? n : 0;
                        if (name.StartsWith("RommClient-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) windows = new(name, url, size);
                        else if (name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase)) linux = new(name, url, size);
                    }
                if (windows is null && linux is null) continue;   // nothing to download (yet)

                bool isPre = r.TryGetProperty("prerelease", out JsonElement pre) && pre.ValueKind == JsonValueKind.True;
                DateTimeOffset published = r.TryGetProperty("published_at", out JsonElement p) && p.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(p.GetString(), out DateTimeOffset when) ? when : default;
                LatestRelease release = new(version.Text, Str(r, "name") ?? "RomM Client " + tag, published, isPre, $"{ReleasesPage}/tag/{tag}", windows, linux);

                if (isPre) { if (preview is null || version > preview.Value.Version) preview = (version, release); }
                else if (stable is null || version > stable.Value.Version) stable = (version, release);
            }

            // An older pre-release than the newest normal release is of no use to anyone.
            bool offerPreview = preview is { } pv && (stable is null || pv.Version > stable.Value.Version);
            Downloads result = new(stable?.Release, offerPreview ? preview!.Value.Release : null);
            return result.Primary is null ? null : result;
        }
    }

    /// <summary>
    /// Whether an address is exactly where this repository serves that file of that release, as the app also requires: the list is
    /// a file on a branch, and a changed one must not send people elsewhere.
    /// </summary>
    private static bool IsDownloadOf(string tag, string name, string url) =>
        IsPlain(tag) && IsPlain(name) && url == $"https://github.com/{Repository}/releases/download/{tag}/{name}";

    /// <summary>Letters, digits, dots, dashes and underscores: nothing an address would treat specially.</summary>
    private static bool IsPlain(string text) => text.Length > 0 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    private static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
