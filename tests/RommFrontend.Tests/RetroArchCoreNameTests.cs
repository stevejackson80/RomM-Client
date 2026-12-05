using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>
/// Under a data folder with an accented letter, RetroArch is given the core's short 8.3 path ("SNES9X~1.DLL") on its command line; its saves and
/// server identity must still follow the core's real name, and saves kept under the short name by earlier versions are carried over.
/// </summary>
public sealed class RetroArchCoreNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-corename-" + Guid.NewGuid().ToString("N"));
    private readonly EmulatorManager _manager;
    private readonly string _exe;

    public RetroArchCoreNameTests()
    {
        AppPaths paths = new(Path.Combine(_root, "José"));
        paths.EnsureCreated();
        _manager = new(paths, new AppSettings(), EmulatorHost.Windows);
        string install = _manager.InstallDir(EmulatorCatalog.RetroArch);
        _exe = Path.Combine(install, "retroarch.exe");
        Directory.CreateDirectory(Path.Combine(install, "cores"));
        File.WriteAllText(_exe, "exe");
        foreach (string core in new[] { "snes9x_libretro", "bsnes_libretro" }) File.WriteAllText(Path.Combine(install, "cores", core + ".dll"), "core");
        File.WriteAllText(Path.Combine(_root, "game.sfc"), "rom");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    private EmulatorRequirement Snes(string core) => new(EmulatorCatalog.RetroArch, "snes", core, true);

    private LaunchContext Launch(string core) => _manager.BuildContext(Snes(core), _exe, Path.Combine(_root, "game.sfc"), [], 42);

    /// <summary>The core's file name as RetroArch would have been told it under this folder ("SNES9X~1").</summary>
    private static string ShortName(LaunchContext ctx) => Path.GetFileNameWithoutExtension(AsciiLaunchPath.ShortPathOf(ctx.CorePath!)!);

    [ShortNamesFact]
    public void Saves_are_filed_under_the_cores_real_name_and_RetroArch_still_gets_a_plain_letter_path()
    {
        LaunchContext ctx = Launch("snes9x_libretro");
        Assert.NotEqual("snes9x_libretro", ShortName(ctx));   // the folder really has a short form

        Assert.Equal("snes9x_libretro", EmulatorCatalog.CoreName(ctx));   // what the firmware folders, the Caprice32 and Saturn checks also go by
        Assert.Equal("snes9x", EmulatorCatalog.RetroArchIdentity(ctx));
        IReadOnlyList<SaveItem> saves = EmulatorCatalog.RetroArchSaves(ctx);
        // Snes9x is the SNES's usual core, so its saves keep the folders they always had.
        Assert.Equal(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42", "game.srm"), saves[0].LocalPath);
        Assert.Equal(Path.Combine(ctx.Paths.Root, "states", "retroarch", "42", "game.state.auto"), saves[1].LocalPath);
        Assert.Equal("retroarch", saves[0].LegacyEmulator);

        string args = EmulatorCatalog.RetroArch.BuildArguments(ctx);
        string core = args.Split('"')[1];   // -L "<core>": the path RetroArch loads the core from
        Assert.True(AsciiLaunchPath.IsAscii(core), core);
        Assert.Equal(ShortName(ctx), Path.GetFileNameWithoutExtension(core));
    }

    [ShortNamesFact]
    public void Another_core_gets_folders_of_its_own_named_for_it()
    {
        LaunchContext ctx = Launch("bsnes_libretro");
        Assert.Equal("bsnes", EmulatorCatalog.RetroArchIdentity(ctx));
        Assert.Equal(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "bsnes_libretro", "42", "game.srm"), EmulatorCatalog.RetroArchSaves(ctx)[0].LocalPath);
    }

    /// <summary>Puts a save and a state where an earlier version kept them for this game under the core's short name.</summary>
    private static (string Saves, string States) OldFolders(LaunchContext ctx, string shortName)
    {
        string saves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", shortName, "42");
        string states = Path.Combine(ctx.Paths.Root, "states", "retroarch", shortName, "42");
        Directory.CreateDirectory(saves);
        Directory.CreateDirectory(states);
        File.WriteAllText(Path.Combine(saves, "game.srm"), "progress");
        File.WriteAllText(Path.Combine(states, "game.state.auto"), "state");
        return (saves, states);
    }

    [ShortNamesFact]
    public void Saves_and_states_kept_under_the_short_name_by_earlier_versions_are_carried_over()
    {
        LaunchContext ctx = Launch("snes9x_libretro");
        (string oldSaves, string oldStates) = OldFolders(ctx, ShortName(ctx));
        string newSaves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42");
        Directory.CreateDirectory(newSaves);
        File.WriteAllText(Path.Combine(newSaves, "other.srm"), "newer");   // something already in the right place is never replaced
        File.WriteAllText(Path.Combine(oldSaves, "other.srm"), "older");

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.Equal("progress", File.ReadAllText(Path.Combine(newSaves, "game.srm")));
        Assert.Equal("newer", File.ReadAllText(Path.Combine(newSaves, "other.srm")));
        Assert.Equal("state", File.ReadAllText(Path.Combine(ctx.Paths.Root, "states", "retroarch", "42", "game.state.auto")));
        Assert.False(File.Exists(Path.Combine(oldSaves, "game.srm")));
        Assert.False(Directory.Exists(oldStates));   // emptied, so taken away
    }

    [ShortNamesFact]
    public void A_short_name_another_installed_core_could_have_had_is_left_alone()
    {
        LaunchContext ctx = Launch("snes9x_libretro");
        string shortName = ShortName(ctx);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(ctx.CorePath)!, "snes9x2010_libretro.dll"), "core");   // also "SNES9X~n"
        (string oldSaves, string oldStates) = OldFolders(ctx, shortName);

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.True(File.Exists(Path.Combine(oldSaves, "game.srm")));
        Assert.True(File.Exists(Path.Combine(oldStates, "game.state.auto")));
        Assert.False(File.Exists(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42", "game.srm")));
    }

    [ShortNamesFact]
    public void Saves_are_carried_over_as_soon_as_the_games_saves_are_listed()
    {
        LaunchContext ctx = Launch("snes9x_libretro");
        OldFolders(ctx, ShortName(ctx));

        IReadOnlyList<SaveItem> items = _manager.SaveItemsFor(Snes("snes9x_libretro"), Path.Combine(_root, "game.sfc"), 42);

        Assert.True(items[0].Exists);   // so the sync, the save menu and the core-change warning see this computer's progress
        Assert.Equal("progress", File.ReadAllText(items[0].LocalPath));
    }

    /// <summary>A cores folder holding these cores, and a data folder with save folders of these names; returns snes9x's core path.</summary>
    private string NameCheckSetup(string[] cores, string[] saveFolders)
    {
        string coresDir = Path.Combine(_root, "plain", "cores");
        Directory.CreateDirectory(coresDir);
        foreach (string core in cores) File.WriteAllText(Path.Combine(coresDir, core + ".dll"), "core");
        foreach (string folder in saveFolders) Directory.CreateDirectory(Path.Combine(_root, "plain", "data", "saves", "retroarch", folder));
        return Path.Combine(coresDir, "snes9x_libretro.dll");
    }

    [Theory]   // runs everywhere: only names and folders
    [InlineData("SNES9X~1", new[] { "snes9x_libretro", "bsnes_libretro" }, new[] { "SNES9X~1", "bsnes_libretro", "snes9x_libretro" }, true)]
    [InlineData("SNES9X~1", new[] { "snes9x_libretro", "snes9x2010_libretro" }, new string[0], false)]   // another core installed now
    [InlineData("SNES9X~1", new[] { "snes9x_libretro" }, new[] { "snes9x2010_libretro" }, false)]          // another core that saved here once
    [InlineData("SN1A2B~1", new[] { "snes9x_libretro" }, new string[0], false)]                             // a hashed name
    [InlineData("SNES9X", new[] { "snes9x_libretro" }, new string[0], false)]                               // no short form at all
    public void A_short_name_counts_as_this_cores_only_when_no_similar_core_could_have_had_it(string shortName, string[] cores, string[] saveFolders, bool only)
    {
        string corePath = NameCheckSetup(cores, saveFolders);
        Assert.Equal(only, EmulatorCatalog.ShortNameIsOnlyThisCores(corePath, shortName, Path.Combine(_root, "plain", "data")));
    }
}
