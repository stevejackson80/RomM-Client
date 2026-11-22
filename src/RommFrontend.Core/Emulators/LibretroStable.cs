using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// libretro's <em>stable</em> RetroArch release (not the nightly build, which is rebuilt every night): the newest version folder under
/// buildbot.libretro.com/stable, whose Windows and Linux folders each hold <c>RetroArch.7z</c> and <c>RetroArch_cores.7z</c> (every core
/// of that release in one archive: libretro keeps no stable build of a single core).
/// </summary>
public sealed record LibretroStable(string Folder, string File = "RetroArch.7z") : DownloadSource
{
    private const string Index = "https://buildbot.libretro.com/stable/";

    /// <summary>The newest stable version, such as "1.22.2".</summary>
    public static async Task<string> LatestVersionAsync(HttpClient http, CancellationToken ct)
    {
        string page = await http.GetStringAsync(Index, ct);
        List<Version> versions = Regex.Matches(page, @"href=""/stable/(\d+(?:\.\d+)+)/""").Select(m => Version.Parse(m.Groups[1].Value)).ToList();
        if (versions.Count == 0) throw new InvalidOperationException("No stable RetroArch version was found on libretro's build server");
        return versions.Max()!.ToString();
    }

    public override async Task<(string, string)> ResolveAsync(HttpClient http, CancellationToken ct) =>
        ($"{Index}{await LatestVersionAsync(http, ct)}/{Folder}/x86_64/{File}", File);

    public override async Task<LatestBuild> ResolveBuildAsync(HttpClient http, CancellationToken ct)
    {
        (string? url, string? name) = await ResolveAsync(http, ct);
        return new LatestBuild(url, name, await LastModifiedAsync(http, url, ct), "v" + url.Split('/')[^4]);
    }
}
