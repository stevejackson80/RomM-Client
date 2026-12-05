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
        LaunchContext ctx = Launch("bsnes_libretro");   // no other SNES core starts with "bsnes_"
        (string oldSaves, string oldStates) = OldFolders(ctx, ShortName(ctx));

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.Equal("progress", File.ReadAllText(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "bsnes_libretro", "42", "game.srm")));
        Assert.Equal("state", File.ReadAllText(Path.Combine(ctx.Paths.Root, "states", "retroarch", "bsnes_libretro", "42", "game.state.auto")));
        Assert.False(Directory.Exists(oldSaves));    // emptied, so taken away
        Assert.False(Directory.Exists(oldStates));
    }

    [ShortNamesFact]
    public void When_a_save_is_in_both_places_the_newer_is_kept_and_the_older_set_beside_it()
    {
        LaunchContext ctx = Launch("bsnes_libretro");
        (string oldSaves, _) = OldFolders(ctx, ShortName(ctx));
        string newSaves = Path.Combine(ctx.Paths.Root, "saves", "retroarch", "bsnes_libretro", "42");
        Directory.CreateDirectory(newSaves);
        File.WriteAllText(Path.Combine(newSaves, "game.srm"), "from before");
        File.SetLastWriteTimeUtc(Path.Combine(newSaves, "game.srm"), DateTime.UtcNow.AddDays(-30));   // the short-name copy is newer
        File.WriteAllText(Path.Combine(newSaves, "other.srm"), "newer here");
        File.WriteAllText(Path.Combine(oldSaves, "other.srm"), "older there");
        File.SetLastWriteTimeUtc(Path.Combine(oldSaves, "other.srm"), DateTime.UtcNow.AddDays(-30));

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.Equal("progress", File.ReadAllText(Path.Combine(newSaves, "game.srm")));
        Assert.Equal("from before", File.ReadAllText(Path.Combine(newSaves, "game.srm.old")));
        Assert.Equal("newer here", File.ReadAllText(Path.Combine(newSaves, "other.srm")));
        Assert.Equal("older there", File.ReadAllText(Path.Combine(newSaves, "other.srm.old")));
        Assert.False(Directory.Exists(oldSaves));
    }

    [ShortNamesFact]
    public void A_short_name_another_core_of_the_platform_could_have_had_is_left_alone()
    {
        LaunchContext ctx = Launch("snes9x_libretro");   // snes9x2010 is a SNES core too, whether installed or not
        Assert.NotEqual("snes9x_libretro", ShortName(ctx));   // there was a short name to refuse
        (string oldSaves, string oldStates) = OldFolders(ctx, ShortName(ctx));

        EmulatorCatalog.RetroArch.Configure!(ctx);

        Assert.True(File.Exists(Path.Combine(oldSaves, "game.srm")));
        Assert.True(File.Exists(Path.Combine(oldStates, "game.state.auto")));
        Assert.False(File.Exists(Path.Combine(ctx.Paths.Root, "saves", "retroarch", "42", "game.srm")));
    }

    [ShortNamesFact]
    public void Saves_are_carried_over_as_soon_as_the_games_saves_are_listed()
    {
        LaunchContext ctx = Launch("bsnes_libretro");
        OldFolders(ctx, ShortName(ctx));

        IReadOnlyList<SaveItem> items = _manager.SaveItemsFor(Snes("bsnes_libretro"), Path.Combine(_root, "game.sfc"), 42);

        Assert.True(items[0].Exists);   // so the sync, the save menu and the core-change warning see this computer's progress
        Assert.Equal("progress", File.ReadAllText(items[0].LocalPath));
    }

    [Theory]   // runs everywhere: only names and the catalog
    [InlineData("bsnes_libretro", "BSNES_~1", "snes", true)]
    [InlineData("snes9x_libretro", "SNES9X~1", "snes", false)]       // snes9x2010 is a SNES core too
    [InlineData("stella_libretro", "STELLA~1", "atari2600", false)]  // and stella2014 an Atari 2600 one
    [InlineData("bsnes_libretro", "BS1A2B~1", "snes", false)]        // a hashed name
    [InlineData("bsnes_libretro", "BSNES", "snes", false)]           // no short form at all
    [InlineData("bsnes_libretro", "BSNES_~1", "not-a-platform", false)]
    public void A_short_name_counts_as_this_cores_only_when_no_other_core_of_the_platform_could_have_had_it(string core, string shortName, string platform, bool only)
    {
        Assert.Equal(only, EmulatorCatalog.ShortNameIsOnlyThisCores(core, shortName, platform));
    }
}
