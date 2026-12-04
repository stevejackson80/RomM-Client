using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>
/// RomM's web player (EmulatorJS) plays a list of systems with a first core for each. Our RetroArch default is the same core where there
/// is one (so a save made in the browser and one made here use the same core), every system it plays is known here, and a platform whose
/// default changed keeps what was already saved.
/// </summary>
public sealed class RommParityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-parity-" + Guid.NewGuid().ToString("N"));

    public RommParityTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private EmulatorManager Manager(AppSettings? settings = null) => new(new AppPaths(_root), settings ?? new AppSettings(), EmulatorHost.Windows);

    [Theory]
    [InlineData("nes", "fceumm_libretro")]
    [InlineData("snes", "snes9x_libretro")]
    [InlineData("atari2600", "stella2014_libretro")]
    [InlineData("colecovision", "gearcoleco_libretro")]
    [InlineData("saturn", "yabause_libretro")]
    [InlineData("tg16", "mednafen_pce_libretro")]
    [InlineData("arcade", "mame2003_plus_libretro")]
    [InlineData("genesis", "genesis_plus_gx_libretro")]
    [InlineData("gba", "mgba_libretro")]
    [InlineData("n64", "mupen64plus_next_libretro")]
    [InlineData("c64", "vice_x64sc_libretro")]
    [InlineData("dos", "dosbox_pure_libretro")]
    [InlineData("amiga", "puae_libretro")]
    public void The_default_core_is_the_one_RomMs_web_player_uses(string platform, string core) =>
        Assert.Equal(core, PlatformCatalog.DefaultCore(platform));

    [Fact]
    public void The_SG_1000_starts_with_PicoDrive_and_the_SC_3000_is_never_offered_Genesis_Plus_GX()
    {
        // Genesis Plus GX starts a .sc file as a Mega Drive, so it is only the SG-1000's second choice and no choice for the SC-3000.
        static string[] Cores(string slug) => [.. EmulatorCatalog.ChoicesFor(slug, EmulatorHost.Windows).Select(c => c.Choice.Core ?? "")];
        Assert.Equal(["picodrive_libretro", "genesis_plus_gx_libretro"], Cores("sg1000"));
        Assert.Equal(["picodrive_libretro"], Cores("sc3000"));
        Assert.Equal("picodrive_libretro", PlatformCatalog.DefaultCore("sg1000"));
        Assert.True(EmulatorCatalog.ChoicesFor("sg1000", EmulatorHost.Windows)[0].IsDefault);
    }

    [Theory]
    [InlineData("game-boy-pocket", "gb")]
    [InlineData("game-boy-micro", "gba")]
    [InlineData("nintendo-dsi", "nds")]
    [InlineData("nintendo-ds-lite", "nds")]
    [InlineData("sega-mega-jet", "genesis")]
    [InlineData("sega-mark-iii", "sms")]
    [InlineData("super-famicom-shvc-001", "snes")]
    [InlineData("supergrafx", "tg16")]
    [InlineData("swancrystal", "wonderswan")]
    [InlineData("fba", "arcade")]
    [InlineData("commodore-64c", "c64")]
    [InlineData("atari-2600-plus", "atari2600")]
    [InlineData("watara-slash-quickshot-supervision", "supervision")]
    [InlineData("supervision", "supervision")]
    public void The_other_names_RomM_files_a_system_under_are_the_same_platform(string slug, string canonical)
    {
        Assert.Equal(canonical, PlatformCatalog.Canonical(slug));
        Assert.NotEmpty(EmulatorCatalog.ChoicesFor(slug, EmulatorHost.Windows));
    }

    [Theory]
    [InlineData("acpc")]
    [InlineData("amiga")]
    [InlineData("amiga-cd32")]
    [InlineData("atari5200")]
    [InlineData("c64")]
    [InlineData("c128")]
    [InlineData("c-plus-4")]
    [InlineData("cpet")]
    [InlineData("vic-20")]
    [InlineData("doom")]
    [InlineData("dos")]
    [InlineData("pc-fx")]
    [InlineData("philips-cd-i")]
    [InlineData("zxs")]
    public void The_systems_that_were_missing_are_now_played_by_RetroArch_on_both_systems(string slug)
    {
        foreach (EmulatorHost? host in new[] { EmulatorHost.Windows, EmulatorHost.Linux })
        {
            IReadOnlyList<EmulatorChoiceInfo> choices = EmulatorCatalog.ChoicesFor(slug, host);
            Assert.NotEmpty(choices);
            Assert.All(choices, c => Assert.Equal("retroarch", c.Emulator.Id));
            Assert.All(choices, c => Assert.NotEqual(c.Choice.Core, PlatformCatalog.CoreLabel(c.Choice.Core!)));   // each has a proper name
        }
    }

    [Fact]
    public void PlayStation_PSP_and_DS_keep_their_own_emulator_as_the_default_and_offer_RomMs_cores_too()
    {
        Assert.Equal("duckstation", EmulatorCatalog.ChoicesFor("psx", EmulatorHost.Windows)[0].Emulator.Id);
        Assert.Equal("ppsspp", EmulatorCatalog.ChoicesFor("psp", EmulatorHost.Windows)[0].Emulator.Id);
        Assert.Equal("melonds", EmulatorCatalog.ChoicesFor("nds", EmulatorHost.Windows)[0].Emulator.Id);
        Assert.Contains(EmulatorCatalog.ChoicesFor("psx", EmulatorHost.Windows), c => c.Choice.Core == "pcsx_rearmed_libretro");
        Assert.Contains(EmulatorCatalog.ChoicesFor("nds", EmulatorHost.Windows), c => c.Choice.Core == "desmume_libretro");
    }

    // ------------------------------------------------------------------ nothing already saved moves

    private LaunchContext Context(EmulatorManager manager, string platform, string core)
    {
        EmulatorRequirement req = new(EmulatorCatalog.RetroArch, platform, core, false);
        return manager.BuildContext(req, Path.Combine(_root, "emulators", "retroarch", "retroarch.exe"), Path.Combine(_root, "Game.nes"), [], 42);
    }

    [Fact]
    public void The_former_default_keeps_the_original_folders_and_server_name_and_the_new_default_has_its_own()
    {
        EmulatorManager manager = Manager();
        Assert.Equal("mesen_libretro", PlatformCatalog.LegacyCore("nes"));
        Assert.Equal("fceumm_libretro", PlatformCatalog.DefaultCore("nes"));

        IReadOnlyList<SaveItem> mesen = EmulatorCatalog.RetroArchSaves(Context(manager, "nes", "mesen_libretro"));
        Assert.EndsWith(Path.Combine("saves", "retroarch", "42", "Game.srm"), mesen[0].LocalPath);          // where it has always been
        Assert.Equal("retroarch", mesen[0].LegacyEmulator);
        Assert.Equal("mesen", mesen[0].Emulator);

        IReadOnlyList<SaveItem> fceumm = EmulatorCatalog.RetroArchSaves(Context(manager, "nes", "fceumm_libretro"));
        Assert.EndsWith(Path.Combine("saves", "retroarch", "fceumm_libretro", "42", "Game.srm"), fceumm[0].LocalPath);
        Assert.Null(fceumm[0].LegacyEmulator);
        Assert.Equal("fceumm", fceumm[0].Emulator);
        Assert.EndsWith(Path.Combine("states", "retroarch", "fceumm_libretro", "42", "Game.state.auto"), fceumm[1].LocalPath);
    }

    [Fact]
    public void A_platform_whose_default_did_not_change_is_untouched()
    {
        IReadOnlyList<SaveItem> saves = EmulatorCatalog.RetroArchSaves(Context(Manager(), "genesis", "genesis_plus_gx_libretro"));
        Assert.EndsWith(Path.Combine("saves", "retroarch", "42", "Game.srm"), saves[0].LocalPath);
        Assert.Equal("retroarch", saves[0].LegacyEmulator);
        Assert.Equal(PlatformCatalog.DefaultCore("genesis"), PlatformCatalog.LegacyCore("genesis"));
    }

    [Fact]
    public void The_save_identity_follows_the_same_rule()
    {
        EmulatorRequirement mesen = new(EmulatorCatalog.RetroArch, "nes", "mesen_libretro", true);
        EmulatorRequirement fceumm = new(EmulatorCatalog.RetroArch, "nes", "fceumm_libretro", true);
        Assert.Equal("retroarch", EmulatorManager.LegacySaveIdentity(mesen));
        Assert.Null(EmulatorManager.LegacySaveIdentity(fceumm));
        Assert.Equal("fceumm", EmulatorManager.SaveIdentity(fceumm));
    }

    // ------------------------------------------------------------------ a player who already has the old core keeps it

    private void InstallCore(string core)
    {
        string dir = Path.Combine(_root, "emulators", "retroarch");
        Directory.CreateDirectory(Path.Combine(dir, "cores"));
        File.WriteAllText(Path.Combine(dir, "retroarch.exe"), "x");
        File.WriteAllText(Path.Combine(dir, "cores", core + ".dll"), "x");
    }

    [Fact]
    public void An_installed_former_default_is_kept_for_a_platform_with_no_choice_and_this_happens_once()
    {
        InstallCore("mesen_libretro");
        AppSettings settings = new();
        settings.SetEmulatorForPlatform("saturn", "retroarch/kronos_libretro");   // an explicit choice is never overwritten
        EmulatorManager manager = Manager(settings);

        Assert.True(manager.KeepFormerDefaults(["nes", "famicom", "saturn", "genesis"]));
        Assert.Equal("retroarch/mesen_libretro", settings.EmulatorForPlatform("nes"));
        Assert.Equal("retroarch/mesen_libretro", settings.EmulatorForPlatform("famicom"));      // a variant name of the same system
        Assert.Equal("retroarch/kronos_libretro", settings.EmulatorForPlatform("saturn"));
        Assert.Null(settings.EmulatorForPlatform("genesis"));                                   // its default did not change
        Assert.True(settings.FormerCoreDefaultsKept);

        settings.SetEmulatorForPlatform("nes", null);                                           // the player goes back to the default
        Assert.False(manager.KeepFormerDefaults(["nes"]));
        Assert.Null(settings.EmulatorForPlatform("nes"));                                       // and it is left alone from then on
    }

    [Fact]
    public void A_former_default_that_was_never_installed_is_not_kept_so_the_new_default_applies()
    {
        InstallCore("genesis_plus_gx_libretro");
        AppSettings settings = new();
        Assert.False(Manager(settings).KeepFormerDefaults(["nes", "saturn", "tg16"]));
        Assert.Null(settings.EmulatorForPlatform("nes"));
        Assert.Equal("fceumm_libretro", EmulatorCatalog.Resolve("nes", null, settings.EmulatorForPlatform("nes"), EmulatorHost.Windows)!.Choice.Core);
    }

    [Theory]
    [InlineData("atari2600")] [InlineData("atari5200")] [InlineData("atari7800")] [InlineData("lynx")] [InlineData("tg16")] [InlineData("pc-fx")]
    [InlineData("neogeo")] [InlineData("arcade")] [InlineData("3do")] [InlineData("virtualboy")] [InlineData("ngp")] [InlineData("wonderswan")]
    [InlineData("colecovision")] [InlineData("saturn")] [InlineData("c64")] [InlineData("amiga")] [InlineData("zxs")] [InlineData("acpc")]
    public void Each_consoles_own_controller_is_made_of_controls_RetroArch_can_bind(string platform)
    {
        Assert.True(PlatformControllers.HasOwn(platform));
        PlatformController controller = PlatformControllers.For(platform);
        Assert.NotEmpty(controller.Slots);
        Assert.Equal(controller.Slots.Count, controller.Slots.Select(s => s.Id).Distinct().Count());   // no control twice
        Assert.All(controller.Slots, s => Assert.NotNull(PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(s.Id))));
    }

    [Fact]
    public void RetroArchs_state_is_filed_after_the_game_as_RomM_names_it_and_falls_back_to_this_computers_name()
    {
        EmulatorManager manager = Manager();
        EmulatorRequirement req = new(EmulatorCatalog.RetroArch, "genesis", "genesis_plus_gx_libretro", false);
        string exe = Path.Combine(_root, "emulators", "retroarch", "retroarch.exe");

        IReadOnlyList<SaveItem> named = EmulatorCatalog.RetroArchSaves(manager.BuildContext(req, exe, Path.Combine(_root, "cache", "Game.md"), [], 42, null, "Sonic The Hedgehog"));
        SaveItem state = named.Single(i => i.Kind == SaveKind.State);
        Assert.Equal("Sonic The Hedgehog", state.ServerBaseName);
        Assert.Matches(@"^Sonic The Hedgehog \[\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}-\d{3}\]\.state$", state.ServerFileName);
        Assert.EndsWith("Game.state.auto", state.LocalPath);                               // RetroArch still writes its own file name here

        SaveItem unnamed = EmulatorCatalog.RetroArchSaves(manager.BuildContext(req, exe, Path.Combine(_root, "cache", "Game.md"), [], 42)).Single(i => i.Kind == SaveKind.State);
        Assert.Equal("Game", unnamed.ServerBaseName);                                      // no RomM name known: the file's own

        Assert.Equal("Game.srm", named.Single(i => i.Kind == SaveKind.Save).ServerFileName);   // saves already carry the game's name
    }
}
