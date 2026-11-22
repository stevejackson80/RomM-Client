using System.Text.Json;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Dolphin publishes its own update feed rather than GitHub releases. It lists a build for each system (Windows .7z, Linux
/// AppImage, ...); <paramref name="UrlPattern"/> picks the one wanted.
/// </summary>
public sealed record DolphinLatest(string UrlPattern = @"-x64\.7z$", string System = "Windows x64") : DownloadSource
{
    public override async Task<(string, string)> ResolveAsync(HttpClient http, CancellationToken ct)
    {
        using (JsonDocument doc = await GetDocumentAsync(http, "https://dolphin-emu.org/update/latest/beta", ct))
        {
            foreach (JsonElement a in doc.RootElement.GetProperty("artifacts").EnumerateArray())
            {
                string url = a.GetProperty("url").GetString()!;
                if (Regex.IsMatch(url, UrlPattern)) return (url, Path.GetFileName(url));
            }
            throw new InvalidOperationException($"No {System} build in the Dolphin feed");
        }
    }

    /// <summary>The same build with the name Dolphin gives it in its feed ("2609b").</summary>
    public override async Task<LatestBuild> ResolveBuildAsync(HttpClient http, CancellationToken ct)
    {
        (string? url, string? name) = await ResolveAsync(http, ct);
        string? label = null;
        try
        {
            using (JsonDocument doc = await GetDocumentAsync(http, "https://dolphin-emu.org/update/latest/beta", ct))
            {
                if (doc.RootElement.TryGetProperty("shortrev", out JsonElement rev) && rev.ValueKind == JsonValueKind.String) label = rev.GetString();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException) { }
        return new LatestBuild(url, name, await LastModifiedAsync(http, url, ct), label);
    }
}
