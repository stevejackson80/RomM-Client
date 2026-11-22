using System.Diagnostics;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// PCSX2 only accepts a settings file it recognises (it must say <c>[UI] SettingsVersion = 1</c>); anything else gets the
/// "settings failed to load, or are the incorrect version" box. It writes a complete default file itself on a first run, so the
/// app lets it do that once and then changes the few settings it needs, instead of creating a partial file of its own.
/// </summary>
public static class Pcsx2Setup
{
    public static string IniPath(string installDir) => Path.Combine(installDir, "inis", "PCSX2.ini");

    /// <summary>True when the file is a settings file PCSX2 accepts.</summary>
    public static bool HasCurrentVersion(string iniPath)
    {
        try { return File.Exists(iniPath) && new IniFile(iniPath).Get("UI", "SettingsVersion") == "1"; }
        catch (IOException) { return false; }   // PCSX2 may be writing it right now
    }

    /// <summary>
    /// Makes sure a valid PCSX2.ini exists. A file written by an earlier version of this app (no version line) is set aside, and
    /// PCSX2 is started out of sight just long enough to write its defaults, which includes the default controller setup.
    /// </summary>
    public static async Task EnsureBaseConfigAsync(string exePath, string installDir, CancellationToken ct, TimeSpan? timeout = null, IReadOnlyDictionary<string, string>? environment = null)
    {
        string ini = IniPath(installDir);
        if (HasCurrentVersion(ini)) return;

        if (File.Exists(ini)) File.Move(ini, ini + ".partial-backup", overwrite: true);
        if (!File.Exists(exePath)) return;

        ProcessStartInfo psi = new(exePath) { WorkingDirectory = installDir, UseShellExecute = false, CreateNoWindow = true };
        if (environment is not null) foreach ((string? key, string? value) in environment) psi.Environment[key] = value;
        using (Process? process = Process.Start(psi))
        {
            if (process is null) return;
            try
            {
                DateTime until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
                long lastSize = -1;
                DateTime stableSince = DateTime.UtcNow;
                while (DateTime.UtcNow < until && !process.HasExited)
                {
                    await Task.Delay(200, ct);
                    if (!HasCurrentVersion(ini)) continue;
                    long size = new FileInfo(ini).Length;
                    if (size != lastSize) { lastSize = size; stableSince = DateTime.UtcNow; }          // still being written
                    else if (DateTime.UtcNow - stableSince > TimeSpan.FromMilliseconds(600)) break;    // complete
                }
            }
            finally
            {
                try { if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); } }
                catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception) { }
            }
        }
    }

    /// <summary>Applies the app's settings on top of PCSX2's own file.</summary>
    public static void Patch(LaunchContext ctx)
    {
        IniFile ini = new(IniPath(ctx.InstallDir));
        // If PCSX2 couldn't be run to write its defaults, a version line still stops the "reset settings?" box.
        if (ini.Get("UI", "SettingsVersion") is null) ini.Set("UI", "SettingsVersion", "1");

        ini.Set("UI", "SetupWizardIncomplete", "false");
        ini.Set("UI", "StartFullscreen", "true");
        string bios = Path.Combine(ctx.InstallDir, "bios");
        string? main = Directory.Exists(bios)
            ? Directory.EnumerateFiles(bios, "*.bin").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault()
            : null;
        if (main != null) ini.Set("Filenames", "BIOS", Path.GetFileName(main));
        // A memory card of its own for each game (made on first use), and a resume state saved when it closes.
        ini.Set("MemoryCards", "Slot1_Enable", "true");
        ini.Set("MemoryCards", "Slot1_Filename", EmulatorSaves.Pcsx2CardName(ctx));
        ini.Set("UI", "SaveStateOnShutdown", ctx.ResumeEnabled ? "true" : "false");
        ini.Set("UI", "ConfirmShutdown", "false");
        ini.Set("AutoUpdater", "CheckAtStartup", "false");   // the app checks for emulator updates itself
        Pcsx2Controls.Apply(ini);
        DuckStationControls.ApplyChoices(ini, ctx, "ps2");   // and anything the player set up for their pad
        ini.Save();
    }
}

/// <summary>
/// PCSX2 binds only keyboard keys by default. This adds the first two gamepads (Xbox, DualShock, DualSense...) through SDL
/// beside them, using the same names as DuckStation, since both read pads the same way.
/// </summary>
public static class Pcsx2Controls
{
    private const string Section = "Pad1";
    private const int PadsBound = 2;

    public static void Apply(IniFile ini)
    {
        foreach ((string? control, string? sdl) in DuckStationControls.PadMap)
        {
            if (ini.HasValue(Section, control, "SDL-")) continue;   // already added, or the player's own gamepad setup
            for (int pad = 0; pad < PadsBound; pad++)
            {
                string value = $"SDL-{pad}/{sdl}";
                if (ini.Get(Section, control) is null && pad == 0) ini.Set(Section, control, value);
                else ini.Append(Section, control, value);
            }
        }
    }
}
