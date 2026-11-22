using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for resume.</summary>
public sealed class ResumeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-resume-" + Guid.NewGuid().ToString("N"));

    public ResumeTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static ResumeStatus Resolve(AppSettings settings, string emulator, string platform, int romId = 1, EmulatorHost? host = null) =>
        ResumePolicy.Resolve(settings, EmulatorCatalog.ById(emulator), host ?? EmulatorHost.Windows, platform, romId);

    // ------------------------------------------------------------------ which emulators can do it

    [Theory]
    [InlineData("retroarch")]
    [InlineData("duckstation")]
    [InlineData("pcsx2")]
    public void Emulators_the_app_can_really_drive_have_resume_available_and_on_by_default(string emulator)
    {
        ResumeStatus status = Resolve(new AppSettings(), emulator, "psx");
        Assert.True(status.Available);
        Assert.True(status.Enabled);
        Assert.Equal(ResumeSource.Default, status.Source);
        Assert.NotEmpty(status.Note);
    }

    [Theory]
    [InlineData("dolphin", "wii", "Dolphin")]
    [InlineData("ppsspp", "psp", "PPSSPP")]
    [InlineData("melonds", "nds", "melonDS")]
    [InlineData("cemu", "wiiu", "Cemu")]
    [InlineData("xemu", "xbox", "xemu")]
    [InlineData("xenia", "xbox360", "Xenia")]
    [InlineData("rpcs3", "ps3", "RPCS3")]
    public void Emulators_the_app_cannot_drive_never_offer_resume_and_say_why(string emulator, string platform, string name)
    {
        AppSettings settings = new();
        settings.SetResumeForPlatform(platform, ResumeChoice.On);   // even if someone asked for it
        settings.SetResumeForGame(1, ResumeChoice.On);

        ResumeStatus status = Resolve(settings, emulator, platform);
        Assert.False(status.Available);
        Assert.False(status.Enabled);                                 // never on
        Assert.Equal(ResumeSource.Unavailable, status.Source);
        Assert.Contains(name, status.Note);                           // the reason names the emulator
        Assert.True(status.Note.Length > 40);                         // and is a real explanation
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Azahar_never_offers_resume_because_its_developers_say_states_are_not_for_long_term_use(bool linux)
    {
        AppSettings settings = new();
        settings.SetResumeForPlatform("3ds", ResumeChoice.On);
        ResumeStatus status = Resolve(settings, "azahar", "3ds", host: linux ? EmulatorHost.Linux : EmulatorHost.Windows);
        Assert.False(status.Available);
        Assert.False(status.Enabled);
        Assert.Contains("short-term", status.Note);
        Assert.Contains("Only the game's own saves are synced", status.Note);
    }

    [Fact]
    public void A_system_with_no_emulator_is_unavailable()
    {
        ResumeStatus status = ResumePolicy.Resolve(new AppSettings(), null, EmulatorHost.Windows, "atari2600", 1);
        Assert.False(status.Available);
        Assert.False(status.Enabled);
    }

    [Fact]
    public void Every_emulator_either_explains_what_it_does_or_why_it_cannot()
    {
        foreach (EmulatorDefinition e in EmulatorCatalog.All)
            foreach (EmulatorHost? host in new[] { EmulatorHost.Windows, EmulatorHost.Linux })
            {
                ResumeSupport support = e.ResumeOn(host);
                Assert.False(string.IsNullOrWhiteSpace(support.Note), $"{e.Id} on {host.Name} has no explanation");
            }
    }

    // ------------------------------------------------------------------ the three levels

    [Fact]
    public void A_games_own_choice_beats_its_platforms_which_beats_the_default()
    {
        AppSettings settings = new();
        Assert.True(Resolve(settings, "duckstation", "psx", 7).Enabled);                         // default: on

        settings.SetResumeForPlatform("psx", ResumeChoice.Off);
        ResumeStatus platform = Resolve(settings, "duckstation", "psx", 7);
        Assert.False(platform.Enabled);
        Assert.Equal(ResumeSource.Platform, platform.Source);

        settings.SetResumeForGame(7, ResumeChoice.On);                                           // this game overrides its platform
        ResumeStatus game = Resolve(settings, "duckstation", "psx", 7);
        Assert.True(game.Enabled);
        Assert.Equal(ResumeSource.Game, game.Source);

        Assert.False(Resolve(settings, "duckstation", "psx", 8).Enabled);                        // another game still follows the platform
        Assert.True(Resolve(settings, "pcsx2", "ps2", 7).Enabled);                               // and another platform is unaffected

        settings.SetResumeForGame(7, ResumeChoice.Default);
        Assert.False(Resolve(settings, "duckstation", "psx", 7).Enabled);                        // back to following the platform
    }

    [Fact]
    public void Platform_choices_are_shared_between_the_names_a_server_may_use_for_a_platform()
    {
        AppSettings settings = new();
        settings.SetResumeForPlatform("playstation-3", ResumeChoice.Off);
        Assert.Equal(ResumeChoice.Off, settings.ResumeForPlatform("ps3"));
        settings.SetResumeForPlatform("PS3", ResumeChoice.Default);
        Assert.Equal(ResumeChoice.Default, settings.ResumeForPlatform("playstation-3"));
        Assert.Empty(settings.ResumeByPlatform);                                                  // the default needs no entry
    }

    [Fact]
    public void Damaged_stored_values_fall_back_to_the_default_and_the_choices_survive_saving()
    {
        AppSettings settings = new();
        settings.ResumeByGame["5"] = "maybe";
        settings.ResumeByGame["6"] = "99";
        settings.ResumeByPlatform["psx"] = "";
        Assert.Equal(ResumeChoice.Default, settings.ResumeForGame(5));
        Assert.Equal(ResumeChoice.Default, settings.ResumeForGame(6));
        Assert.Equal(ResumeChoice.Default, settings.ResumeForPlatform("psx"));

        SettingsStore store = new(Path.Combine(_root, "settings.json"));
        AppSettings saved = new();
        saved.SetResumeForGame(7, ResumeChoice.Off);
        saved.SetResumeForPlatform("snes", ResumeChoice.On);
        store.Save(saved);
        AppSettings loaded = store.Load();
        Assert.Equal(ResumeChoice.Off, loaded.ResumeForGame(7));
        Assert.Equal(ResumeChoice.On, loaded.ResumeForPlatform("snes"));
    }

    // ------------------------------------------------------------------ the emulators follow the choice

    private LaunchContext Context(string id, bool resume, string? rom = null, int romId = 3)
    {
        string install = Path.Combine(_root, "emulators", id);
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = rom ?? Path.Combine(_root, "game.bin"), InstallDir = install, ExePath = Path.Combine(install, id + ".exe"), PlatformSlug = "psx",
            RomId = romId, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows, ResumeEnabled = resume,
        };
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Duckstation_saves_a_state_on_exit_only_when_resume_is_on(bool resume, string expected)
    {
        LaunchContext ctx = Context("duckstation", resume);
        EmulatorCatalog.ById("duckstation")!.Configure!(ctx);
        Assert.Equal(expected, new IniFile(Path.Combine(ctx.InstallDir, "settings.ini")).Get("Main", "SaveStateOnExit"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Duckstation_and_pcsx2_load_the_saved_state_at_start_only_when_resume_is_on(bool resume)
    {
        EmulatorDefinition duck = EmulatorCatalog.ById("duckstation")!;
        EmulatorDefinition pcsx2 = EmulatorCatalog.ById("pcsx2")!;
        LaunchContext d = Context("duckstation", resume);
        LaunchContext p = Context("pcsx2", resume);
        Directory.CreateDirectory(Path.GetDirectoryName(EmulatorSaves.DuckStationResume(d))!);
        File.WriteAllText(EmulatorSaves.DuckStationResume(d), "state");
        Directory.CreateDirectory(Path.GetDirectoryName(EmulatorSaves.Pcsx2Resume(p))!);
        File.WriteAllText(EmulatorSaves.Pcsx2Resume(p), "state");

        Assert.Equal(resume, duck.BuildArguments(d).Contains("-statefile"));
        Assert.Equal(resume, pcsx2.BuildArguments(p).Contains("-statefile"));
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Pcsx2_saves_a_state_on_shutdown_only_when_resume_is_on(bool resume, string expected)
    {
        LaunchContext ctx = Context("pcsx2", resume);
        Directory.CreateDirectory(Path.Combine(ctx.InstallDir, "inis"));
        File.WriteAllText(Pcsx2Setup.IniPath(ctx.InstallDir), "[UI]\nSettingsVersion = 1\n");
        Pcsx2Setup.Patch(ctx);
        Assert.Equal(expected, new IniFile(Pcsx2Setup.IniPath(ctx.InstallDir)).Get("UI", "SaveStateOnShutdown"));
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Retroarch_saves_and_loads_a_state_automatically_only_when_resume_is_on(bool resume, string expected)
    {
        LaunchContext ctx = Context("retroarch", resume);
        EmulatorCatalog.RetroArch.Configure!(ctx);
        string[] lines = File.ReadAllLines(Path.Combine(ctx.InstallDir, "retroarch.cfg"));
        Assert.Contains($"savestate_auto_save = \"{expected}\"", lines);
        Assert.Contains($"savestate_auto_load = \"{expected}\"", lines);
    }

    [Fact]
    public void With_resume_off_the_saved_state_is_neither_downloaded_nor_sent_but_the_games_own_save_still_is()
    {
        AppPaths paths = new(_root);
        paths.EnsureCreated();
        AppSettings settings = new();
        EmulatorManager manager = new(paths, settings, EmulatorHost.Windows);
        EmulatorDefinition duck = EmulatorCatalog.ById("duckstation")!;
        Directory.CreateDirectory(manager.InstallDir(duck));
        File.WriteAllText(Path.Combine(manager.InstallDir(duck), duck.ExeName), "x");          // "installed"
        EmulatorRequirement req = manager.GetRequirement("psx")!;
        Assert.True(req.Installed);

        IReadOnlyList<SaveItem> on = manager.SaveItemsFor(req, Path.Combine(_root, "Game.cue"), 9);
        Assert.Contains(on, i => i.Kind == SaveKind.Save);
        Assert.Contains(on, i => i.Kind == SaveKind.State);

        settings.SetResumeForPlatform("psx", ResumeChoice.Off);
        IReadOnlyList<SaveItem> off = manager.SaveItemsFor(req, Path.Combine(_root, "Game.cue"), 9);
        Assert.Contains(off, i => i.Kind == SaveKind.Save);                                      // memory cards: always
        Assert.DoesNotContain(off, i => i.Kind == SaveKind.State);

        settings.SetResumeForGame(9, ResumeChoice.On);                                           // this one game turns it back on
        Assert.Contains(manager.SaveItemsFor(req, Path.Combine(_root, "Game.cue"), 9), i => i.Kind == SaveKind.State);
    }
}
