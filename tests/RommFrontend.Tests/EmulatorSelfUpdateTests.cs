using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>The app looks for newer emulators itself, so the emulators' own "an update is available" boxes are switched off.</summary>
public sealed class EmulatorSelfUpdateTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-selfupd-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string platform, string id, string exe)
    {
        EmulatorManager manager = new(new AppPaths(_root), new AppSettings(), EmulatorHost.Windows);
        EmulatorRequirement req = manager.GetRequirement(platform)!;
        string dir = Path.Combine(_root, "emulators", id);
        Directory.CreateDirectory(dir);
        return manager.BuildContext(req, Path.Combine(dir, exe), Path.Combine(_root, "game.bin"), [], 1);
    }

    private static string Text(LaunchContext ctx, params string[] relative) => File.ReadAllText(Path.Combine([ctx.InstallDir, .. relative]));

    [Fact]
    public void DuckStation_does_not_check_at_start_up()
    {
        LaunchContext ctx = Context("psx", "duckstation", "duckstation-qt-x64-ReleaseLTCG.exe");
        EmulatorCatalog.ById("duckstation")!.Configure!(ctx);
        IniFile ini = new(Path.Combine(ctx.InstallDir, "settings.ini"));
        Assert.Equal("false", ini.Get("AutoUpdater", "CheckAtStartup"));
    }

    [Fact]
    public void Dolphin_has_no_update_track()
    {
        LaunchContext ctx = Context("ngc", "dolphin", "Dolphin.exe");
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);
        IniFile ini = new(Path.Combine(ctx.InstallDir, "User", "Config", "Dolphin.ini"));
        Assert.Equal("", ini.Get("AutoUpdate", "UpdateTrack"));
    }

    [Fact]
    public void Azahar_does_not_check_at_start_up()
    {
        LaunchContext ctx = Context("3ds", "azahar", "azahar.exe");
        EmulatorCatalog.ById("azahar")!.Configure!(ctx);
        IniFile ini = new(Path.Combine(ctx.InstallDir, "user", "config", "qt-config.ini"));
        Assert.Equal("false", ini.Get("UI", @"Updater\check_for_update_on_start"));
        Assert.Equal("false", ini.Get("UI", @"Updater\check_for_update_on_start\default"));
    }

    [Fact]
    public void PCSX2_does_not_check_at_start_up()
    {
        LaunchContext ctx = Context("ps2", "pcsx2", "pcsx2-qt.exe");
        Pcsx2Setup.Patch(ctx);
        Assert.Equal("false", new IniFile(Pcsx2Setup.IniPath(ctx.InstallDir)).Get("AutoUpdater", "CheckAtStartup"));
    }

    [Fact]
    public void RPCS3_does_not_check_at_start_up()
    {
        LaunchContext ctx = Context("ps3", "rpcs3", "rpcs3.exe");
        Rpcs3Setup.TurnOffPrompts(ctx);
        Assert.Equal("false", new IniFile(Rpcs3Setup.GuiSettingsFile(ctx)).Get("Meta", "checkUpdateStart"));
    }

    [Fact]
    public void Cemu_and_PPSSPP_already_had_theirs_off()
    {
        LaunchContext cemu = Context("wiiu", "cemu", "Cemu.exe");
        EmulatorCatalog.ById("cemu")!.Configure!(cemu);
        Assert.Contains("<check_update>false</check_update>", Text(cemu, "portable", "settings.xml"));

        LaunchContext psp = Context("psp", "ppsspp", "PPSSPPWindows64.exe");
        EmulatorCatalog.ById("ppsspp")!.Configure!(psp);
        Assert.Equal("False", new IniFile(Path.Combine(psp.InstallDir, "memstick", "PSP", "SYSTEM", "ppsspp.ini")).Get("General", "CheckForNewVersion"));
    }
}
