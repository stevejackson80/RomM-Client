using System.Diagnostics;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for PCSX2 setup.</summary>
public sealed class Pcsx2SetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-pcsx2-" + Guid.NewGuid().ToString("N"));

    public Pcsx2SetupTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Install()
    {
        string dir = Path.Combine(_root, "pcsx2");
        Directory.CreateDirectory(Path.Combine(dir, "inis"));
        return dir;
    }

    private LaunchContext Context(string install) => new()
    {
        RomPath = "C:\\g\\GTA.iso", InstallDir = install, ExePath = Path.Combine(install, "pcsx2-qt.exe"), PlatformSlug = "ps2",
        BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), RomId = 7,
    };

    private const string Defaults =
        "[UI]\nSettingsVersion = 1\nConfirmShutdown = true\nSetupWizardIncomplete = true\n\n" +
        "[Pad1]\nType = DualShock2\nUp = Keyboard/Up\nCross = Keyboard/K\nL2 = Keyboard/1\n\n[Pad2]\nType = None\n";

    [Fact]
    public void A_settings_file_without_the_version_line_is_what_triggers_pcsx2s_reset_box()
    {
        string install = Install();
        File.WriteAllText(Pcsx2Setup.IniPath(install), "[UI]\nSetupWizardIncomplete = false\nStartFullscreen = true\n");   // what the app used to write
        Assert.False(Pcsx2Setup.HasCurrentVersion(Pcsx2Setup.IniPath(install)));

        File.WriteAllText(Pcsx2Setup.IniPath(install), Defaults);
        Assert.True(Pcsx2Setup.HasCurrentVersion(Pcsx2Setup.IniPath(install)));
    }

    [Fact]
    public async Task A_file_without_the_version_is_set_aside_not_deleted()
    {
        string install = Install();
        string ini = Pcsx2Setup.IniPath(install);
        File.WriteAllText(ini, "[UI]\nStartFullscreen = true\n");

        await Pcsx2Setup.EnsureBaseConfigAsync(Path.Combine(install, "missing.exe"), install, default);

        Assert.False(File.Exists(ini));
        Assert.Equal("[UI]\nStartFullscreen = true\n", File.ReadAllText(ini + ".partial-backup"));
    }

    [Fact]
    public async Task A_valid_file_is_left_untouched()
    {
        string install = Install();
        File.WriteAllText(Pcsx2Setup.IniPath(install), Defaults);

        await Pcsx2Setup.EnsureBaseConfigAsync(Path.Combine(install, "missing.exe"), install, default);

        Assert.Equal(Defaults, File.ReadAllText(Pcsx2Setup.IniPath(install)));
        Assert.False(File.Exists(Pcsx2Setup.IniPath(install) + ".partial-backup"));
    }

    [WindowsFact]
    public async Task On_a_first_run_pcsx2_is_started_to_write_its_defaults_and_then_stopped()
    {
        string install = Install();
        // Stand-in for pcsx2-qt.exe: cmd.exe waits for input, so it keeps running until it is stopped.
        string exe = Path.Combine(install, "pcsx2-qt.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
        string ini = Pcsx2Setup.IniPath(install);
        Task writer = Task.Run(async () => { await Task.Delay(500); File.WriteAllText(ini, Defaults); });   // PCSX2 writing its defaults

        await Pcsx2Setup.EnsureBaseConfigAsync(exe, install, default, TimeSpan.FromSeconds(10));
        await writer;

        Assert.True(Pcsx2Setup.HasCurrentVersion(ini));

        // It was not left running. A process that was just killed can stay listed for a moment, so allow a short wait,
        // and only count the one started from this test's own copy.
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (StillRunning(exe) && DateTime.UtcNow < deadline) await Task.Delay(100);
        Assert.False(StillRunning(exe));
    }

    private static bool StillRunning(string exe)
    {
        foreach (Process p in System.Diagnostics.Process.GetProcessesByName("pcsx2-qt"))
        {
            try
            {
                if (!p.HasExited && string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* it just exited */ }
            finally { p.Dispose(); }
        }
        return false;
    }

    [Fact]
    public void The_apps_settings_go_on_top_of_pcsx2s_own_file_and_keep_everything_else()
    {
        string install = Install();
        File.WriteAllText(Pcsx2Setup.IniPath(install), Defaults + "\n[GS]\nUpscaleMultiplier = 3\n");

        Pcsx2Setup.Patch(Context(install));

        string text = File.ReadAllText(Pcsx2Setup.IniPath(install));
        Assert.Contains("SettingsVersion = 1", text);
        Assert.Contains("SetupWizardIncomplete = false", text);
        Assert.Contains("ConfirmShutdown = false", text);
        Assert.Contains("StartFullscreen = true", text);
        Assert.Contains("Slot1_Filename = romm-7.ps2", text);
        Assert.Contains("UpscaleMultiplier = 3", text);
    }

    [Fact]
    public void If_pcsx2_could_not_write_defaults_a_version_line_is_added_so_the_reset_box_still_does_not_appear()
    {
        string install = Install();
        Pcsx2Setup.Patch(Context(install));
        Assert.True(Pcsx2Setup.HasCurrentVersion(Pcsx2Setup.IniPath(install)));
    }

    [Fact]
    public void Gamepads_are_added_beside_the_keyboard_keys_pcsx2_wrote()
    {
        string file = Path.Combine(_root, "pad.ini");
        File.WriteAllText(file, Defaults);
        IniFile ini = new(file);

        Pcsx2Controls.Apply(ini);
        ini.Save();

        List<string> lines = File.ReadAllLines(file).Select(l => l.Trim()).ToList();
        List<string> pad1 = lines.SkipWhile(l => l != "[Pad1]").Skip(1).TakeWhile(l => !l.StartsWith('[')).ToList();
        Assert.Contains("Cross = Keyboard/K", pad1);        // the keyboard stays
        Assert.Contains("Cross = SDL-0/A", pad1);
        Assert.Contains("Cross = SDL-1/A", pad1);
        Assert.Contains("L2 = SDL-0/+LeftTrigger", pad1);
        Assert.Contains("LLeft = SDL-0/-LeftX", pad1);
        Assert.DoesNotContain("SDL-0/Cross", string.Join('\n', pad1));
    }

    [Fact]
    public void Gamepad_bindings_are_added_only_once_and_the_players_own_are_respected()
    {
        string file = Path.Combine(_root, "pad.ini");
        File.WriteAllText(file, Defaults);
        IniFile ini = new(file);
        Pcsx2Controls.Apply(ini);
        ini.Save();
        string once = File.ReadAllText(file);

        IniFile again = new(file);
        Pcsx2Controls.Apply(again);
        again.Save();
        Assert.Equal(once, File.ReadAllText(file));

        File.WriteAllText(file, Defaults.Replace("Cross = Keyboard/K", "Cross = Keyboard/K\nCross = SDL-0/B"));   // the player chose B for Cross
        IniFile custom = new(file);
        Pcsx2Controls.Apply(custom);
        custom.Save();
        List<string> cross = File.ReadAllLines(file).Where(l => l.StartsWith("Cross", StringComparison.Ordinal)).ToList();
        Assert.Equal(["Cross = Keyboard/K", "Cross = SDL-0/B"], cross);
    }

    [Fact]
    public void Ini_values_can_be_checked_by_prefix_across_repeated_lines()
    {
        string file = Path.Combine(_root, "x.ini");
        File.WriteAllText(file, "[A]\nk = Keyboard/X\nk = SDL-0/A\n[B]\nk = Keyboard/Y\n");
        IniFile ini = new(file);
        Assert.True(ini.HasValue("A", "k", "SDL-"));
        Assert.False(ini.HasValue("B", "k", "SDL-"));
        Assert.False(ini.HasValue("C", "k", "SDL-"));
    }
}
