using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>Where an emulator package comes from. Resolved at install time so "latest" stays latest.</summary>
public abstract record DownloadSource
{
    /// <summary>Downloads and parses a JSON document (a release feed) without reflection.</summary>
    protected static async Task<JsonDocument> GetDocumentAsync(HttpClient http, string url, CancellationToken ct)
    {
        await using (Stream stream = await http.GetStreamAsync(url, ct))
        {
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
    }

    public abstract Task<(string Url, string FileName)> ResolveAsync(HttpClient http, CancellationToken ct);

    /// <summary>The latest build and when it was published (for the update check). By default the date is the file's own "Last-Modified".</summary>
    public virtual async Task<LatestBuild> ResolveBuildAsync(HttpClient http, CancellationToken ct)
    {
        (string? url, string? name) = await ResolveAsync(http, ct);
        return new LatestBuild(url, name, await LastModifiedAsync(http, url, ct), null);
    }

    /// <summary>When the server says a file was last changed, or null if it does not say.</summary>
    protected static async Task<DateTimeOffset?> LastModifiedAsync(HttpClient http, string url, CancellationToken ct)
    {
        using (HttpRequestMessage request = new(HttpMethod.Head, url))
        {
            using (HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                return response.IsSuccessStatusCode ? response.Content.Headers.LastModified : null;
            }
        }
    }
}

/// <summary>A build ready to download: where from, its file name, when it came out (null if unknown) and a name for it ("v2.1") if it has one.</summary>
public sealed record LatestBuild(string Url, string FileName, DateTimeOffset? Published, string? Label);

public sealed record DirectUrl(string Url) : DownloadSource
{
    public override Task<(string, string)> ResolveAsync(HttpClient http, CancellationToken ct) =>
        Task.FromResult((Url, Path.GetFileName(new Uri(Url).AbsolutePath)));
}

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

public sealed class LaunchContext
{
    public required string RomPath { get; init; }
    /// <summary>The system the emulator is running on (defaults to this one).</summary>
    public EmulatorHost Host { get; init; } = EmulatorHost.Current;
    public required string InstallDir { get; init; }
    public required string ExePath { get; init; }
    public required string PlatformSlug { get; init; }
    public string? CorePath { get; init; }
    /// <summary>The RomM id of the game being launched (0 when unknown); keeps each game's saves apart.</summary>
    public int RomId { get; init; }
    /// <summary>The game's name as RomM has it (its file name without the extension), when known: what a state is named after on the server.</summary>
    public string? GameName { get; init; }
    /// <summary>Name to use for emulators that need a player profile (the server login name, tidied up as needed).</summary>
    public string? PlayerName { get; init; }
    public required IReadOnlyList<string> BiosFiles { get; init; }
    public required AppPaths Paths { get; init; }
    /// <summary>The controller connected when the game was started, if any (for emulators that must be told which one to read).</summary>
    public GamepadInfo? Gamepad { get; init; }
    /// <summary>The gamepad control for each control of the platform's controller (slot id to control), as the player set it up for this pad; empty = every default.</summary>
    public IReadOnlyDictionary<string, Controllers.PadControl> Controls { get; init; } = new Dictionary<string, Controllers.PadControl>();
    /// <summary>True when the player changed any of <see cref="Controls"/> from the default for this pad and platform.</summary>
    public bool ControlsCustomised { get; init; }
    /// <summary>The switches of the platform's controller the player has turned on (see <c>ControllerToggle</c>), by id.</summary>
    public IReadOnlySet<string> Toggles { get; init; } = new HashSet<string>();
    /// <summary>True when the last game for this emulator and platform was started with changed controls and this one has none: the emulator's own files still hold the old ones, so every control is written again.</summary>
    public bool ControlsRestore { get; init; }
    /// <summary>Whether this game keeps a resume point (loads one when it starts, saves one when it closes): the player's choice, when the emulator can do it.</summary>
    public bool ResumeEnabled { get; init; } = true;
    /// <summary>How the player wants this Wii game's pointer driven (a per-game choice).</summary>
    public WiiPointerMode WiiPointer { get; init; }
    /// <summary>Environment variables every process this app starts for the emulator needs (on Linux, where its settings and data go).</summary>
    public IReadOnlyDictionary<string, string> ProcessEnvironment { get; init; } = new Dictionary<string, string>();
}

/// <summary>Describes one emulator: how to get it, configure it, and start it.</summary>
public sealed class EmulatorDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>
    /// The name without the platform some names carry in brackets ("RPCS3 (PS3)" is "RPCS3", "Xenia Canary (Xbox 360)" is "Xenia Canary"),
    /// for places that already say which platform it is, such as the Discord status ("PlayStation 3 on RPCS3") and the Playing screen.
    /// </summary>
    public string ShortName
    {
        get
        {
            int bracket = Name.IndexOf(" (", StringComparison.Ordinal);
            return bracket > 0 ? Name[..bracket] : Name;
        }
    }
    public required DownloadSource Source { get; init; }
    public required string ExeName { get; init; }

    /// <summary>
    /// Whether the app can keep a resume point (a save state) for this emulator: see <see cref="ResumeSupport"/>. Nothing is
    /// claimed unless the app really can load a state when a game starts and save one when it closes.
    /// </summary>
    public ResumeSupport Resume { get; init; } = ResumeSupport.No("The app can't keep a resume point for this emulator yet.");
    /// <summary>The answer on Linux when it differs from <see cref="Resume"/>.</summary>
    public ResumeSupport? ResumeLinux { get; init; }

    public ResumeSupport ResumeOn(EmulatorHost host) => host.IsLinux && ResumeLinux is not null ? ResumeLinux : Resume;

    /// <summary>The Linux build, or null if this emulator isn't available on Linux yet.</summary>
    public LinuxBuild? Linux { get; init; }

    public bool IsAvailableOn(EmulatorHost host) => !host.IsLinux || Linux is not null;

    public DownloadSource SourceFor(EmulatorHost host) => host.IsLinux ? Linux!.Source : Source;

    public string ExeNameFor(EmulatorHost host) => host.IsLinux ? Linux!.ExeName : ExeName;

    public string ApproxSizeFor(EmulatorHost host) => host.IsLinux && Linux is { ApproxSize.Length: > 0 } l ? l.ApproxSize : ApproxSize;
    /// <summary>Approximate download size shown in the install prompt.</summary>
    public string ApproxSize { get; init; } = "";
    /// <summary>Canonical platform keys this emulator handles (see <see cref="PlatformCatalog"/>).</summary>
    public required string[] Platforms { get; init; }
    /// <summary>Called before every launch; must be idempotent. Writes portable markers, config, BIOS.</summary>
    public Action<LaunchContext>? Configure { get; init; }
    public required Func<LaunchContext, string> BuildArguments { get; init; }
    /// <summary>
    /// Optional: turns the path the cache hands over into what the emulator is started with (for example the game folder inside
    /// an unpacked ZIP). Used wherever the game's path is needed, so saves and launching agree.
    /// </summary>
    public Func<string, string>? ResolveRomPath { get; init; }
    /// <summary>
    /// Optional step run once the game file is on disk and before the emulator starts (e.g. making a 3DS game Azahar accepts).
    /// May take a while, so it reports progress; throw to stop the launch with a message for the player.
    /// </summary>
    public Func<LaunchContext, IProgress<(string stage, double fraction)>?, CancellationToken, Task>? PrepareRom { get; init; }
    /// <summary>Optional async pre-launch step (e.g. RPCS3 firmware install).</summary>
    public Func<LaunchContext, CancellationToken, Task>? Prepare { get; init; }
    /// <summary>
    /// Optional check of the platform's firmware files (and the emulator's install folder), run before the (possibly large) game download.
    /// Returns a message to show the player, or null when everything needed is there.
    /// </summary>
    public Func<IReadOnlyList<string>, string, string?>? CheckFirmware { get; init; }
    /// <summary>Where this emulator keeps one game's save data, for syncing with the server. Null = not supported yet.</summary>
    public Func<LaunchContext, IReadOnlyList<SaveItem>>? SaveItems { get; init; }
    /// <summary>Before launch: put this game's synced save data where the emulator reads it (for emulators with one shared save folder).</summary>
    public Action<LaunchContext>? RestoreSaves { get; init; }
    /// <summary>Right after the emulator starts (e.g. to load a saved state once the game is running). Must not throw.</summary>
    public Func<LaunchContext, System.Diagnostics.Process, CancellationToken, Task>? AfterStart { get; init; }
    /// <summary>Just before the frontend closes the emulator (e.g. to save a state, for emulators that cannot do it themselves).</summary>
    public Func<LaunchContext, System.Diagnostics.Process, CancellationToken, Task>? BeforeStop { get; init; }
    /// <summary>For "start fresh": remove this game's save data from the emulator's own folders (run before the synced store is cleared).</summary>
    public Action<LaunchContext>? ClearSaves { get; init; }
    /// <summary>After the game closes (given when it started): gather the files it wrote into this game's own save store.</summary>
    public Action<LaunchContext, DateTime>? CaptureSaves { get; init; }

    /// <summary>
    /// Puts a game's downloadable content (the files the server keeps in the game's dlc folder, downloaded to the given folder)
    /// where this emulator looks for it. Null when the emulator has nothing to install, in which case it is not downloaded. It may return
    /// what it did, including pieces it left out because they were not right (see <see cref="DlcInstallResult"/>), or null.
    /// </summary>
    public Func<LaunchContext, string, CancellationToken, Task<DlcInstallResult?>>? InstallDlc { get; init; }
    /// <summary>Extra environment variables for the emulator process (e.g. to switch off a driver that hangs on some machines).</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }
    /// <summary>Environment variables that depend on the launch (for example SDL's rewritten mapping for the pad in use).</summary>
    public Func<LaunchContext, IReadOnlyDictionary<string, string>?>? LaunchEnvironment { get; init; }
    /// <summary>The emulator's settings file, for options that are values in it (see <see cref="OptionChoice.Config"/>); null when it has none.</summary>
    public Func<LaunchContext, string>? ConfigFile { get; init; }
    /// <summary>How <see cref="ConfigFile"/> is laid out.</summary>
    public ConfigFormat ConfigFormat { get; init; }
    /// <summary>Settings the player can change per platform or per game without knowing the command line (see <see cref="EmulatorOption"/>).</summary>
    public IReadOnlyList<EmulatorOption> Options { get; init; } = [];
    public bool IsRetroArch { get; init; }
}

/// <summary>The kinds of settings file the app can write values into.</summary>
public enum ConfigFormat
{
    /// <summary>[Section] / key = value (also TOML with plain values).</summary>
    Ini,
    /// <summary>A Qt settings file: every key has a "key\default" partner that says whether the value is the default.</summary>
    QtIni,
    /// <summary>key = "value" lines with no sections (RetroArch).</summary>
    Flat,
    /// <summary>Two-level YAML (RPCS3's config.yml).</summary>
    Yaml,
    /// <summary>XML under a root element (Cemu's settings.xml): the section is the path of parent elements ("Graphic"), the key an element in it.</summary>
    Xml,
}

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
