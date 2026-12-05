using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>
/// Under a data folder with an accented letter, RetroArch is given the core's short 8.3 path ("SNES9X~1.DLL"); its saves, firmware and server
/// identity must still follow the core's real name.
/// </summary>
public sealed class RetroArchCoreNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-corename-" + Guid.NewGuid().ToString("N"));

    public RetroArchCoreNameTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A launch of a SNES game in Snes9x, RetroArch and the core installed under a folder named "José"; null when the drive gives no short names.</summary>
    private LaunchContext? AccentedLaunch() => AccentedLaunch(out _, out _);

    /// <summary>The same launch, with the manager and the requirement it was built from.</summary>
    private LaunchContext? AccentedLaunch(out EmulatorManager manager, out EmulatorRequirement req)
    {
        AppPaths paths = new(Path.Combine(_root, "José"));
        paths.EnsureCreated();
        manager = new(paths, new AppSettings(), EmulatorHost.Windows);
        string install = manager.InstallDir(EmulatorCatalog.RetroArch);
        string exe = Path.Combine(install, "retroarch.exe");
        Directory.CreateDirectory(Path.Combine(install, "cores"));
        File.WriteAllText(exe, "exe");
        File.WriteAllText(Path.Combine(install, "cores", "snes9x_libretro.dll"), "core");
        string rom = Path.Combine(_root, "game.sfc");
        File.WriteAllText(rom, "rom");
        req = new(EmulatorCatalog.RetroArch, "snes", "snes9x_libretro", true);
        try { return manager.BuildContext(req, exe, rom, [], 42); }
        catch (InvalidOperationException) { return null; }   // a drive with 8.3 names turned off: RetroArch can't be given the path at all
    }

    [WindowsFact]   // only Windows shortens the core's path
    public void Saves_are_filed_under_the_cores_real_name_under_an_accented_folder()
    {
        if (AccentedLaunch() is not { } ctx) return;
        Assert.NotEqual("snes9x_libretro", Path.GetFileNameWithoutExtension(ctx.CorePath));   // the path really was shortened

        Assert.Equal("snes9x", EmulatorCatalog.RetroArchIdentity(ctx));
        IReadOnlyList<SaveItem> saves = EmulatorCatalog.RetroArchSaves(ctx);
        // Snes9x is the SNES's usual core, so its saves keep the folders they always had.
        Assert.Equal(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42", "game.srm"), saves[0].LocalPath);
        Assert.Equal(Path.Combine(ctx.Paths.Root, "states", "retroarch", "42", "game.state.auto"), saves[1].LocalPath);
        Assert.Equal("retroarch", saves[0].LegacyEmulator);
    }

    [WindowsFact]
    public void Saves_kept_under_the_short_name_by_earlier_versions_are_carried_over()
    {
        if (AccentedLaunch() is not { } ctx) return;
        string shortName = Path.GetFileNameWithoutExtension(ctx.CorePath)!;
        string oldSaves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", shortName, "42");
        string oldStates = Path.Combine(ctx.Paths.Root, "states", "retroarch", shortName, "42");
        Directory.CreateDirectory(oldSaves);
        Directory.CreateDirectory(oldStates);
        File.WriteAllText(Path.Combine(oldSaves, "game.srm"), "progress");
        File.WriteAllText(Path.Combine(oldStates, "game.state.auto"), "state");
        string newSaves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42");
        Directory.CreateDirectory(newSaves);
        File.WriteAllText(Path.Combine(newSaves, "other.srm"), "newer");   // something already in the right place is never replaced
        File.WriteAllText(Path.Combine(oldSaves, "other.srm"), "older");

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.Equal("progress", File.ReadAllText(Path.Combine(newSaves, "game.srm")));
        Assert.Equal("state", File.ReadAllText(Path.Combine(ctx.Paths.Root, "states", "retroarch", "42", "game.state.auto")));
        Assert.Equal("newer", File.ReadAllText(Path.Combine(newSaves, "other.srm")));
        Assert.False(File.Exists(Path.Combine(oldSaves, "game.srm")));
        Assert.False(Directory.Exists(oldStates));   // emptied, so taken away
    }

    [WindowsFact]
    public void Saves_are_carried_over_before_they_are_compared_with_the_servers()
    {
        if (AccentedLaunch(out EmulatorManager manager, out EmulatorRequirement req) is not { } ctx) return;
        string oldSaves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", Path.GetFileNameWithoutExtension(ctx.CorePath)!, "42");
        Directory.CreateDirectory(oldSaves);
        File.WriteAllText(Path.Combine(oldSaves, "game.srm"), "progress");

        IReadOnlyList<SaveItem> items = manager.SaveItemsFor(req, Path.Combine(_root, "game.sfc"), 42);

        Assert.True(items[0].Exists);   // so the sync sees this computer's progress, not an empty slot
        Assert.Equal("progress", File.ReadAllText(items[0].LocalPath));
    }

    [Fact]
    public void Without_a_short_path_nothing_changes()
    {
        string install = Path.Combine(_root, "retroarch");
        LaunchContext ctx = new()
        {
            RomPath = Path.Combine(_root, "game.sfc"), InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"), PlatformSlug = "genesis",
            CorePath = Path.Combine(install, "cores", "picodrive_libretro.dll"), BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), RomId = 7,
        };
        Assert.Equal("picodrive", EmulatorCatalog.RetroArchIdentity(ctx));   // no CoreName given: read from the path, as before
    }
}
