using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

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
    /// <summary>
    /// The platforms <see cref="PrepareRom"/> is for, when not every one (RetroArch prepares only Magnavox Odyssey and DOS games). Others skip it before
    /// a launch context is built, which matters because building one has side effects (a plain-letter link to the game, or an error, under an
    /// accented folder).
    /// </summary>
    public IReadOnlyCollection<string>? PrepareRomPlatforms { get; init; }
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
    /// <summary>Changes the player's option switches into ones the installed build accepts; null when they are passed as they are.</summary>
    public Func<LaunchContext, string, string>? FitOptions { get; init; }
    /// <summary>Whether the build at this program path (null when none is installed) has no use for the option with this id.</summary>
    public Func<string?, string, bool>? LacksOption { get; init; }
    /// <summary>
    /// True when <see cref="InstallDlc"/> also takes the game's updates (the files in the server folder's update subfolder), fetched into the same
    /// folder under "update". It sorts them out from the files themselves (Xenia keeps a title update the way it keeps downloadable content).
    /// </summary>
    public bool UpdatesWithDlc { get; init; }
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
