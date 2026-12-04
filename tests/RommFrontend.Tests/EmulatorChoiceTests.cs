using System.IO.Compression;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator choice.</summary>
public sealed class EmulatorChoiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-choice-" + Guid.NewGuid().ToString("N"));
    public EmulatorChoiceTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static string Keys(string platform, EmulatorHost? host = null) =>
        string.Join(",", EmulatorCatalog.ChoicesFor(platform, host ?? EmulatorHost.Windows).Select(c => c.Choice.Key));

    // ------------------------------------------------------------------ files a core can't open

    [Fact]
    public void A_core_is_only_refused_the_files_it_cannot_open()
    {
        Assert.True(PlatformCatalog.CannotOpen("genesis_plus_gx_libretro", "Space Invaders.SC"));
        Assert.False(PlatformCatalog.CannotOpen("genesis_plus_gx_libretro", "Zaxxon.sg"));
        Assert.False(PlatformCatalog.CannotOpen("picodrive_libretro", "Space Invaders.sc"));
        Assert.False(PlatformCatalog.CannotOpen(null, "Space Invaders.sc"));
        // The player is told which of the platform's cores can open it instead.
        Assert.Equal("picodrive_libretro", PlatformCatalog.CoreThatCanOpen("sg1000", "Space Invaders.sc"));
        Assert.Equal("picodrive_libretro", PlatformCatalog.CoreThatCanOpen("sg1000", "Zaxxon.sg"));
        Assert.Null(PlatformCatalog.CoreThatCanOpen("no-such-platform", "Zaxxon.sg"));
    }

    [Fact]
    public void A_zipped_game_is_looked_into_for_a_file_the_core_cannot_open()
    {
        // RetroArch unpacks a ZIP and hands the core the file inside, so a .sc in a ZIP fails in Genesis Plus GX too.
        string zipped = Path.Combine(_root, "Space Invaders.zip");
        using (ZipArchive zip = ZipFile.Open(zipped, ZipArchiveMode.Create))
        {
            zip.CreateEntry("Space Invaders.sc");
        }
        EmulatorRequirement gx = new(EmulatorCatalog.ById("retroarch")!, "sg1000", "genesis_plus_gx_libretro", true);
        EmulatorRequirement pico = new(EmulatorCatalog.ById("retroarch")!, "sg1000", "picodrive_libretro", true);
        Assert.Equal("Space Invaders.sc", EmulatorManager.FileTheCoreCannotOpen(gx, zipped));
        Assert.Null(EmulatorManager.FileTheCoreCannotOpen(pico, zipped));
        Assert.Equal("Zaxxon.SC", EmulatorManager.FileTheCoreCannotOpen(gx, Path.Combine(_root, "Zaxxon.SC")));   // a file kept as it is
        string notZip = Path.Combine(_root, "Broken.zip");
        File.WriteAllText(notZip, "not a zip");
        Assert.Null(EmulatorManager.FileTheCoreCannotOpen(gx, notZip));
    }

    // ------------------------------------------------------------------ which emulators are valid

    [Fact]
    public void A_platform_offers_every_emulator_and_core_that_can_play_it_with_the_default_first()
    {
        Assert.Equal("retroarch/genesis_plus_gx_libretro,retroarch/picodrive_libretro,retroarch/blastem_libretro", Keys("genesis"));
        Assert.Equal("retroarch/genesis_plus_gx_libretro,retroarch/picodrive_libretro", Keys("segacd"));
        Assert.Equal("retroarch/picodrive_libretro", Keys("sega32"));
        // Genesis Plus GX starts a .sc file as a Mega Drive: it is the SG-1000's second choice and never offered for the SC-3000.
        Assert.Equal("retroarch/picodrive_libretro,retroarch/genesis_plus_gx_libretro", Keys("sg1000"));
        Assert.Equal("retroarch/picodrive_libretro", Keys("sc3000"));
        Assert.Equal("duckstation,retroarch/pcsx_rearmed_libretro,retroarch/mednafen_psx_hw_libretro", Keys("psx"));   // DuckStation is the default; RomM's web player cores are the alternatives
        Assert.Equal("dolphin", Keys("wii"));
        Assert.Equal("dolphin", Keys("ngc"));
        Assert.Equal("", Keys("zx-spectrum-next-xyz"));       // nothing plays it
        Assert.True(EmulatorCatalog.ChoicesFor("genesis").First().IsDefault);
        Assert.Single(EmulatorCatalog.ChoicesFor("genesis"), c => c.IsDefault);
    }

    [Fact]
    public void Platform_aliases_are_understood_and_the_same_choices_exist_on_linux()
    {
        Assert.Equal(Keys("genesis"), Keys("genesis-slash-megadrive"));
        Assert.Equal(Keys("genesis"), Keys("genesis", EmulatorHost.Linux));
        Assert.Equal("pcsx2", Keys("ps2", EmulatorHost.Linux));
    }

    [Fact]
    public void Every_core_offered_is_labelled_and_the_first_is_the_one_used_by_default()
    {
        foreach ((string? platform, string[]? cores) in PlatformCatalog.RetroArchCoreOptions)
        {
            Assert.Equal(cores.Length, cores.Distinct().Count());
            Assert.All(cores, c =>
            {
                Assert.EndsWith("_libretro", c);
                Assert.DoesNotContain("_libretro", PlatformCatalog.CoreLabel(c));      // a real name, not the file name
            });
            Assert.Equal(cores[0], PlatformCatalog.RetroArchCores[platform]);
            Assert.Equal(cores[0], PlatformCatalog.DefaultCore(platform));
        }
        Assert.Equal("Genesis Plus GX", PlatformCatalog.CoreLabel("genesis_plus_gx_libretro"));
        Assert.Equal("RetroArch · PicoDrive", EmulatorCatalog.ChoicesFor("genesis").Single(c => c.Choice.Core == "picodrive_libretro").Label);
    }

    // ------------------------------------------------------------------ which one is used

    [Fact]
    public void A_games_own_choice_beats_its_platforms_which_beats_the_default()
    {
        Assert.Equal("genesis_plus_gx_libretro", EmulatorCatalog.Resolve("genesis", null, null)!.Choice.Core);
        Assert.Equal("picodrive_libretro", EmulatorCatalog.Resolve("genesis", null, "retroarch/picodrive_libretro")!.Choice.Core);
        Assert.Equal("blastem_libretro", EmulatorCatalog.Resolve("genesis", "retroarch/blastem_libretro", "retroarch/picodrive_libretro")!.Choice.Core);
    }

    [Fact]
    public void A_choice_that_is_not_valid_is_ignored_wherever_it_came_from()
    {
        // Dolphin cannot play Genesis, and blastem is not a Sega CD core: both fall back
        Assert.Equal("genesis_plus_gx_libretro", EmulatorCatalog.Resolve("genesis", "dolphin", null)!.Choice.Core);
        Assert.Equal("genesis_plus_gx_libretro", EmulatorCatalog.Resolve("segacd", "retroarch/blastem_libretro", null)!.Choice.Core);
        Assert.Equal("picodrive_libretro", EmulatorCatalog.Resolve("genesis", "dolphin", "retroarch/picodrive_libretro")!.Choice.Core);   // the next level still counts
        Assert.Null(EmulatorCatalog.Resolve("zx-spectrum-next-xyz", "dolphin", null));
        Assert.Null(EmulatorCatalog.Match(EmulatorCatalog.ChoicesFor("wii"), "retroarch/mesen_libretro"));
    }

    [Fact]
    public void A_choice_stored_as_just_retroarch_means_its_usual_core()
    {
        // how the setting was written before cores could be chosen
        Assert.Equal("genesis_plus_gx_libretro", EmulatorCatalog.Resolve("genesis", null, "retroarch")!.Choice.Core);
        Assert.Equal("retroarch", EmulatorCatalog.ForPlatform("genesis", new Dictionary<string, string> { ["genesis"] = "retroarch" })!.Id);
        Assert.Equal("retroarch/picodrive_libretro", EmulatorChoice.Parse("retroarch/picodrive_libretro")!.Key);
        Assert.Equal("dolphin", EmulatorChoice.Parse("dolphin")!.Key);
        Assert.Null(EmulatorChoice.Parse(""));
        Assert.Null(EmulatorChoice.Parse(null));
    }

    [Fact]
    public void The_requirement_for_a_game_uses_its_own_core_and_other_games_are_not_affected()
    {
        AppSettings settings = new();
        settings.SetEmulatorForPlatform("genesis", "retroarch/picodrive_libretro");
        settings.SetEmulatorForGame(7, "retroarch/blastem_libretro");
        EmulatorManager manager = new(new AppPaths(_root), settings, EmulatorHost.Windows);

        Assert.Equal("blastem_libretro", manager.GetRequirement("genesis", 7)!.Core);       // its own
        Assert.Equal("picodrive_libretro", manager.GetRequirement("genesis", 8)!.Core);     // the platform's
        Assert.Equal("picodrive_libretro", manager.GetRequirement("genesis")!.Core);
        Assert.False(manager.GetRequirement("genesis", 7)!.Installed);                      // nothing is installed in a fresh folder
        Assert.Equal("retroarch", manager.GetRequirement("genesis", 7)!.Emulator.Id);
    }

    [Fact]
    public void The_chosen_core_is_the_one_that_is_launched()
    {
        AppSettings settings = new();
        settings.SetEmulatorForGame(7, "retroarch/picodrive_libretro");
        EmulatorManager manager = new(new AppPaths(_root), settings, EmulatorHost.Windows);
        EmulatorRequirement req = manager.GetRequirement("genesis", 7)!;
        LaunchContext ctx = manager.BuildContext(req, Path.Combine(_root, "emulators", "retroarch", "retroarch.exe"), Path.Combine(_root, "Game.md"), [], 7);

        Assert.EndsWith("picodrive_libretro.dll", ctx.CorePath);
        Assert.Contains("picodrive_libretro", EmulatorCatalog.RetroArch.BuildArguments(ctx));
    }

    // ------------------------------------------------------------------ saves belong to the emulator and core

    private LaunchContext Context(string core, int romId = 7) => new()
    {
        RomPath = Path.Combine(_root, "Sonic.md"), InstallDir = _root, ExePath = Path.Combine(_root, "retroarch.exe"), PlatformSlug = "genesis",
        RomId = romId, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
        CorePath = Path.Combine(_root, "cores", core + ".dll"),
    };

    [Fact]
    public void The_usual_core_keeps_the_folders_and_the_server_name_it_always_had()
    {
        IReadOnlyList<SaveItem> items = EmulatorCatalog.RetroArchSaves(Context("genesis_plus_gx_libretro"));
        Assert.All(items, i => Assert.Equal("genesis_plus_gx", i.Emulator));       // named like every other core
        Assert.All(items, i => Assert.Equal("retroarch", i.LegacyEmulator));                // what older versions filed it under
        Assert.Equal(Path.Combine(_root, "saves", "retroarch", "7", "Sonic.srm"), items[0].LocalPath);
        Assert.Equal(Path.Combine(_root, "states", "retroarch", "7", "Sonic.state.auto"), items[1].LocalPath);
    }

    [Fact]
    public void Another_core_gets_folders_and_a_server_name_of_its_own_so_two_cores_never_share_a_save()
    {
        IReadOnlyList<SaveItem> usual = EmulatorCatalog.RetroArchSaves(Context("genesis_plus_gx_libretro"));
        IReadOnlyList<SaveItem> pico = EmulatorCatalog.RetroArchSaves(Context("picodrive_libretro"));

        Assert.All(pico, i => Assert.Equal("picodrive", i.Emulator));
        Assert.Equal(Path.Combine(_root, "saves", "retroarch", "picodrive_libretro", "7", "Sonic.srm"), pico[0].LocalPath);
        Assert.Equal(Path.Combine(_root, "states", "retroarch", "picodrive_libretro", "7", "Sonic.state.auto"), pico[1].LocalPath);
        Assert.NotEqual(usual[0].LocalPath, pico[0].LocalPath);
        Assert.NotEqual(usual[1].LocalPath, pico[1].LocalPath);
        Assert.Equal("picodrive_libretro", pico[0].Core);
    }

    [Fact]
    public void The_identity_used_to_find_a_games_progress_matches_what_its_saves_are_filed_under()
    {
        AppSettings settings = new();
        settings.SetEmulatorForGame(8, "retroarch/picodrive_libretro");
        EmulatorManager manager = new(new AppPaths(_root), settings, EmulatorHost.Windows);

        Assert.Equal("genesis_plus_gx", EmulatorManager.SaveIdentity(manager.GetRequirement("genesis", 7)!));
        Assert.Equal("picodrive", EmulatorManager.SaveIdentity(manager.GetRequirement("genesis", 8)!));
        Assert.Equal("dolphin", EmulatorManager.SaveIdentity(manager.GetRequirement("wii", 9)!));
        Assert.Equal(EmulatorCatalog.RetroArchSaves(Context("picodrive_libretro"))[0].Emulator, EmulatorManager.SaveIdentity(manager.GetRequirement("genesis", 8)!));
    }

    // ------------------------------------------------------------------ stored settings

    [Fact]
    public void The_choices_are_stored_and_removed_and_survive_a_restart()
    {
        string file = Path.Combine(_root, "settings.json");
        AppSettings s = new();
        s.SetEmulatorForPlatform("genesis", "retroarch/picodrive_libretro");
        s.SetEmulatorForGame(7, "retroarch/blastem_libretro");
        new SettingsStore(file).Save(s);

        AppSettings back = new SettingsStore(file).Load();
        Assert.Equal("retroarch/picodrive_libretro", back.EmulatorForPlatform("genesis"));
        Assert.Equal("retroarch/blastem_libretro", back.EmulatorForGame(7));
        Assert.Null(back.EmulatorForGame(8));

        back.SetEmulatorForGame(7, null);
        back.SetEmulatorForPlatform("genesis", null);
        Assert.Empty(back.EmulatorByGame);
        Assert.Empty(back.EmulatorOverrides);
    }

    [Fact]
    public void Only_the_core_is_a_download_when_retroarch_is_already_installed()
    {
        EmulatorManager manager = new(new AppPaths(_root), new AppSettings(), EmulatorHost.Windows);

        EmulatorRequirement fresh = manager.GetRequirement("genesis", 7)!;
        Assert.False(fresh.Installed);
        Assert.Equal("~200 MB and ~230 MB of cores, kept for the next one", manager.DownloadSize(fresh));   // RetroArch, and the one archive its cores come in

        Directory.CreateDirectory(Path.Combine(_root, "emulators", "retroarch"));
        File.WriteAllText(Path.Combine(_root, "emulators", "retroarch", "retroarch.exe"), "x");
        EmulatorRequirement coreMissing = manager.GetRequirement("genesis", 7)!;
        Assert.False(coreMissing.Installed);                                       // the core is not there yet
        Assert.Equal("~230 MB, all of RetroArch's cores, kept for the next one", manager.DownloadSize(coreMissing));   // the stable cores come in one archive

        Directory.CreateDirectory(Path.Combine(_root, "emulators", ".cores"));
        File.WriteAllText(Path.Combine(_root, "emulators", ".cores", "v1.22.2-windows-RetroArch_cores.7z"), "x");   // once that is here, the next core costs nothing
        Assert.Equal("a few MB", manager.DownloadSize(coreMissing));
        File.Delete(Path.Combine(_root, "emulators", ".cores", "v1.22.2-windows-RetroArch_cores.7z"));
        Assert.Equal("~230 MB, all of RetroArch's cores, kept for the next one", manager.DownloadSize(coreMissing));
        Directory.CreateDirectory(Path.Combine(_root, "emulators", ".cores", "v1.22.2-windows"));
        File.WriteAllText(Path.Combine(_root, "emulators", ".cores", "v1.22.2-windows", "gambatte_libretro.dll.zip"), "x");   // the cores kept as zips cost nothing too
        Assert.Equal("a few MB", manager.DownloadSize(coreMissing));

        Assert.Equal(EmulatorCatalog.ById("dolphin")!.ApproxSizeFor(EmulatorHost.Windows), manager.DownloadSize(manager.GetRequirement("wii", 9)!));   // others: their own size
    }
}
