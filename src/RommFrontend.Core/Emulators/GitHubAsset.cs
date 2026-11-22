using System.Text.Json;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>Latest GitHub release asset whose name matches <see cref="AssetPattern"/>.</summary>
public sealed record GitHubAsset(string Repo, string AssetPattern) : DownloadSource
{
    public override async Task<(string, string)> ResolveAsync(HttpClient http, CancellationToken ct)
    {
        LatestBuild build = await ResolveBuildAsync(http, ct);
        return (build.Url, build.FileName);
    }

    public override async Task<LatestBuild> ResolveBuildAsync(HttpClient http, CancellationToken ct)
    {
        using (JsonDocument doc = await GetDocumentAsync(http, $"https://api.github.com/repos/{Repo}/releases/latest", ct))
        {
            Regex rx = new(AssetPattern, RegexOptions.IgnoreCase);
            DateTimeOffset? published = doc.RootElement.TryGetProperty("published_at", out JsonElement at) && at.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(at.GetString(), out DateTimeOffset when) ? when : (DateTimeOffset?)null;
            string? tag = doc.RootElement.TryGetProperty("tag_name", out JsonElement t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            foreach (JsonElement a in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                string name = a.GetProperty("name").GetString()!;
                if (!rx.IsMatch(name)) continue;
                // An asset uploaded later than the release was published (builds that are replaced in place) is the better date.
                DateTimeOffset? uploaded = a.TryGetProperty("updated_at", out JsonElement up) && up.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(up.GetString(), out DateTimeOffset w) ? w : (DateTimeOffset?)null;
                return new LatestBuild(a.GetProperty("browser_download_url").GetString()!, name, uploaded > published ? uploaded : published, tag);
            }
            throw new InvalidOperationException($"No asset matching /{AssetPattern}/ in latest release of {Repo}");
        }
    }
}
