using System.Diagnostics;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// RPCS3 (PlayStation 3). It needs Sony's official firmware (PS3UPDAT.PUP, kept on the RomM server as the platform's firmware)
/// installed once, and a few settings so that it starts fullscreen, asks nothing when the game is closed, and exits when the
/// game ends (otherwise a closed game could leave RPCS3 running, and the app would wait for it).
/// </summary>
public static class Rpcs3Setup
{
    public const string FirmwareMissing =
        "PlayStation 3 games need Sony's firmware file, PS3UPDAT.PUP, to be installed in RPCS3 first. " +
        "Add it to your RomM server as firmware for the PlayStation 3 platform, then try again.";

    public static string? FindPup(IEnumerable<string> biosFiles) =>
        biosFiles.FirstOrDefault(f => f.EndsWith(".pup", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True once the firmware has been installed: RPCS3 unpacks it into its dev_flash folder (a fresh RPCS3 has the folders, but
    /// empty). This, not a program's exit code, is how success is judged: headless RPCS3 exits with 0 even when the install
    /// failed, and has crashed while closing after a good one.
    /// </summary>
    public static bool FirmwareInstalled(string installDir)
    {
        string sys = Path.Combine(installDir, "dev_flash", "sys");
        return Directory.Exists(sys) && Directory.EnumerateFiles(sys, "*", SearchOption.AllDirectories).Any();
    }

    /// <summary>The message to show before a game is downloaded when the firmware can't be installed, or null when all is well.</summary>
    public static string? CheckFirmware(IReadOnlyList<string> biosFiles, string installDir) =>
        FirmwareInstalled(installDir) || FindPup(biosFiles) is not null ? null : FirmwareMissing;

    /// <summary>RPCS3 keeps its settings (config.yml, input profiles) in a "config" folder on Windows but straight in its data folder on Linux.</summary>
    public static string ConfigDir(LaunchContext ctx) => ctx.Host.IsLinux ? ctx.InstallDir : Path.Combine(ctx.InstallDir, "config");

    public static string ConfigFile(LaunchContext ctx) => Path.Combine(ConfigDir(ctx), "config.yml");

    /// <summary>The settings this app needs, on top of whatever RPCS3 has written itself (a file that doesn't exist yet is started).</summary>
    public static void Configure(LaunchContext ctx)
    {
        YamlSettings settings = new(ConfigFile(ctx));
        settings.Set("Miscellaneous", "Exit RPCS3 when process finishes", "true");
        settings.Set("Miscellaneous", "Start games in fullscreen mode", "true");
        settings.Set("Miscellaneous", "Automatically start games after boot", "true");
        settings.Set("Miscellaneous", "Show shader compilation hint", "false");
        settings.Set("Miscellaneous", "Show autosave/autoload hint", "false");
        settings.Save();
        TurnOffPrompts(ctx);
        Rpcs3Controls.Apply(ctx);   // a fresh RPCS3 has player 1 on the keyboard
    }

    /// <summary>RPCS3 keeps its window settings in GuiConfigs/CurrentSettings.ini (in its data folder on both systems).</summary>
    public static string GuiSettingsFile(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "GuiConfigs", "CurrentSettings.ini");

    /// <summary>
    /// The yes/no and information boxes RPCS3 offers to stop showing ("Don't show again" stores false under these names in the
    /// [main_window] group). A controller can't answer them, and the one asking whether to exit when the game is closed was the
    /// first thing to get in the way.
    /// </summary>
    internal static readonly string[] Prompts =
    [
        "confirmationBoxExitGame",   // "Exit?" when the game is closed
        "confirmationBoxBootGame",   // "Stop the current game and start this one?"
        "confirmationRestart",       // "Restart RPCS3 for this to take effect?"
        "confirmationObsoleteCfg",   // "This configuration is obsolete"
        "infoBoxEnabledWelcome",     // the first-run welcome
        "infoBoxEnabledInstallPUP",  // "Firmware installed"
        "infoBoxEnabledInstallPKG",  // "Package installed"
    ];

    public static void TurnOffPrompts(LaunchContext ctx)
    {
        IniFile ini = new(GuiSettingsFile(ctx));
        foreach (string key in Prompts) ini.Set("main_window", key, "false");
        ini.Set("Meta", "checkUpdateStart", "false");   // the app checks for emulator updates itself
        ini.Save();
    }

    /// <summary>
    /// Installs the firmware the first time, with no windows: <c>--headless --installfw</c> installs it directly. (Without
    /// <c>--headless</c> RPCS3 opens its full window, asks "Install firmware?" and shows progress and success boxes that a
    /// controller can't answer, and then stays open.) Says plainly when it can't be done.
    /// </summary>
    public static async Task EnsureFirmwareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct, TimeSpan? timeout = null)
    {
        if (FirmwareInstalled(ctx.InstallDir)) return;
        string pup = FindPup(ctx.BiosFiles) ?? throw new InvalidOperationException(FirmwareMissing);

        progress?.Report(("Installing the PlayStation 3 firmware", double.NaN));
        ProcessStartInfo psi = new(ctx.ExePath, $"--headless --installfw \"{pup}\"")
        { WorkingDirectory = ctx.InstallDir, UseShellExecute = false, CreateNoWindow = true };
        foreach ((string? key, string? value) in ctx.ProcessEnvironment) psi.Environment[key] = value;
        using (Process process = Process.Start(psi) ?? throw new InvalidOperationException("RPCS3 could not be started to install the firmware."))
        {

            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(timeout ?? TimeSpan.FromMinutes(10));
                try { await process.WaitForExitAsync(limit.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    throw new InvalidOperationException("Installing the PlayStation 3 firmware took too long and was stopped. Try again.");
                }

                if (!FirmwareInstalled(ctx.InstallDir))
                    throw new InvalidOperationException(
                        $"RPCS3 could not install the PlayStation 3 firmware ({Path.GetFileName(pup)}). Check that it is Sony's official PS3UPDAT.PUP; " +
                        "RPCS3's own log (RPCS3.log in its folder) says why.");
            }
        }
    }

    /// <summary>The safety net at launch: the firmware must be in place before RPCS3 is started.</summary>
    public static Task PrepareAsync(LaunchContext ctx, CancellationToken ct) => EnsureFirmwareAsync(ctx, null, ct);
}
