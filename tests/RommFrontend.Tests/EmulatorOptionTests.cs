using System.Diagnostics;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Json;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator option.</summary>
public sealed class EmulatorOptionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-opt-" + Guid.NewGuid().ToString("N"));
    public EmulatorOptionTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static EmulatorDefinition Dolphin => EmulatorCatalog.ById("dolphin")!;

    private static ResolvedOption Get(IReadOnlyList<ResolvedOption> all, string id) => all.Single(r => r.Option.Id == id);

    // ------------------------------------------------------------------ the catalog

    [Fact]
    public void Every_option_is_well_formed()
    {
        foreach (EmulatorDefinition? e in EmulatorCatalog.All.Where(e => e.Options.Count > 0))
        {
            Assert.Equal(e.Options.Count, e.Options.Select(o => o.Id).Distinct().Count());
            foreach (EmulatorOption o in e.Options)
            {
                Assert.False(string.IsNullOrWhiteSpace(o.Label), $"{e.Id}/{o.Id}");
                Assert.True(o.Description.Length > 10, $"{e.Id}/{o.Id} needs an explanation");
                Assert.True(o.Choices.Count >= 2, $"{e.Id}/{o.Id}");
                Assert.Equal(o.Choices.Count, o.Choices.Select(c => c.Value).Distinct().Count());
                Assert.All(o.Choices, c =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(c.Label));
                    Assert.DoesNotContain('"', c.Arguments);               // no quoting to get wrong
                    Assert.True(c.Arguments.Length == 0 || c.Arguments.StartsWith('-'), $"{e.Id}/{o.Id}/{c.Value}: {c.Arguments}");
                });
                // the emulator's default, when recorded, is one of the choices
                if (o.DefaultValue is not null) Assert.Contains(o.Choices, c => c.Value == o.DefaultValue);
                // a settings-file option writes a value for every choice, and its default is known so it can be put back
                if (o.IsConfigOption)
                {
                    Assert.All(o.Choices, c => Assert.NotEmpty(c.Config!));
                    Assert.NotNull(o.DefaultValue);
                    Assert.NotNull(e.ConfigFile);
                    Assert.All(o.Choices.SelectMany(c => c.Config!), w => Assert.False(string.IsNullOrWhiteSpace(w.Key)));
                }
            }
        }
    }

    [Fact]
    public void Every_emulator_offers_options_and_the_text_arguments_are_for_anything_else()
    {
        foreach (EmulatorDefinition e in EmulatorCatalog.All)
            Assert.NotEmpty(e.Options);
    }

    [Fact]
    public void Dolphin_options_use_the_names_its_own_source_defines()
    {
        // "-C System.Section.Key=Value": the graphics system is named "Graphics", the main one "Dolphin"
        List<string> args = Dolphin.Options.SelectMany(o => o.Choices).Select(c => c.Arguments).ToList();
        Assert.All(args.SelectMany(a => a.Split(" -C ").Select(x => x.Replace("-C ", ""))),
            a => Assert.Matches(@"^(Graphics|Dolphin)\.[A-Za-z]+\.[A-Za-z]+=\S+$", a));
        Assert.DoesNotContain(args, a => a.Contains("GFX."));
        Assert.Equal("-C Graphics.Settings.InternalResolution=3", Dolphin.Options.Single(o => o.Id == "resolution").Choices.Single(c => c.Value == "3x").Arguments);
        Assert.Equal("-C Dolphin.Core.OverclockEnable=True -C Dolphin.Core.Overclock=1.5", Dolphin.Options.Single(o => o.Id == "overclock").Choices.Single(c => c.Value == "150").Arguments);
    }

    [Fact]
    public void Xenia_and_the_ps_emulators_use_their_documented_switches()
    {
        IReadOnlyList<EmulatorOption> xenia = EmulatorCatalog.ById("xenia")!.Options;
        Assert.Equal("--vsync=false", xenia.Single(o => o.Id == "vsync").Choices[1].Arguments);
        Assert.Equal("--draw_resolution_scale_x=2 --draw_resolution_scale_y=2", xenia.Single(o => o.Id == "resolution").Choices.Single(c => c.Value == "2x").Arguments);
        Assert.Equal("--postprocess_antialiasing=fxaa", xenia.Single(o => o.Id == "antialiasing").Choices.Single(c => c.Value == "fxaa").Arguments);

        // controller input: the choice of backend, both sticks' dead zone, vibration (all documented in Xenia's own config)
        EmulatorOption hid = xenia.Single(o => o.Id == "hid");
        Assert.Equal("any", hid.DefaultValue);
        Assert.Equal("--hid=sdl", hid.Choices.Single(c => c.Value == "sdl").Arguments);
        Assert.Equal("--hid=xinput", hid.Choices.Single(c => c.Value == "xinput").Arguments);
        Assert.DoesNotContain(hid.ChoicesFor(EmulatorHost.Linux), c => c.Value == "xinput");   // there is no XInput on Linux
        Assert.Equal("--left_stick_deadzone_percentage=0.1 --right_stick_deadzone_percentage=0.1", xenia.Single(o => o.Id == "deadzone").Choices.Single(c => c.Value == "medium").Arguments);
        Assert.Equal("--vibration=false", xenia.Single(o => o.Id == "vibration").Choices[1].Arguments);

        foreach (string? id in new[] { "pcsx2", "duckstation" })
        {
            EmulatorOption boot = EmulatorCatalog.ById(id)!.Options.Single(o => o.Id == "fastboot");
            Assert.True(boot.IsSwitch);
            Assert.Equal("-fastboot", boot.Choices[0].Arguments);
            Assert.Equal("-slowboot", boot.Choices[1].Arguments);
        }
    }

    [Fact]
    public void Choices_that_only_exist_on_windows_are_not_offered_on_linux()
    {
        EmulatorOption backend = Dolphin.Options.Single(o => o.Id == "backend");
        Assert.Contains(backend.ChoicesFor(EmulatorHost.Windows), c => c.Value == "d3d12");
        Assert.DoesNotContain(backend.ChoicesFor(EmulatorHost.Linux), c => c.Value is "d3d12" or "d3d11");
        Assert.Contains(backend.ChoicesFor(EmulatorHost.Linux), c => c.Value == "vulkan");
        Assert.Null(backend.Find("d3d12", EmulatorHost.Linux));    // a stored Windows-only choice is ignored there
    }

    // ------------------------------------------------------------------ platform, game and what is inherited

    [Fact]
    public void A_game_follows_its_platform_until_it_has_a_choice_of_its_own()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("wii", "dolphin", "resolution", "2x");
        s.SetOptionForPlatform("wii", "dolphin", "vsync", "on");

        ResolvedOption none = Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 7), "resolution");
        Assert.Equal("2x", none.Effective!.Value);
        Assert.Equal(OptionSource.Platform, none.Source);
        Assert.Null(none.GameChoice);

        s.SetOptionForGame(7, "dolphin", "resolution", "4x");
        IReadOnlyList<ResolvedOption> game = EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 7);
        Assert.Equal("4x", Get(game, "resolution").Effective!.Value);
        Assert.Equal(OptionSource.Game, Get(game, "resolution").Source);
        Assert.Equal("2x", Get(game, "resolution").PlatformChoice!.Value);     // what it would have been is still known
        Assert.Equal(OptionSource.Platform, Get(game, "vsync").Source);        // the others still follow the platform
        Assert.Equal(OptionSource.Default, Get(game, "dualcore").Source);

        // another game is unaffected, and so is the platform's own view
        Assert.Equal("2x", Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 8), "resolution").Effective!.Value);
        Assert.Equal("2x", Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 0), "resolution").Effective!.Value);
    }

    [Fact]
    public void Removing_a_choice_returns_to_the_level_above()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("wii", "dolphin", "dualcore", "on");
        s.SetOptionForGame(7, "dolphin", "dualcore", "off");
        Assert.Equal("off", Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 7), "dualcore").Effective!.Value);

        s.SetOptionForGame(7, "dolphin", "dualcore", null);
        Assert.Equal("on", Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 7), "dualcore").Effective!.Value);
        Assert.Empty(s.OptionsByGame);

        s.SetOptionForPlatform("wii", "dolphin", "dualcore", null);
        Assert.Equal(OptionSource.Default, Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 7), "dualcore").Source);
        Assert.Empty(s.OptionsByPlatform);
    }

    [Fact]
    public void Choices_are_kept_apart_by_platform_and_by_emulator()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("wii", "dolphin", "vsync", "on");
        Assert.Equal(OptionSource.Default, Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "ngc", 0), "vsync").Source);   // another platform
        Assert.Null(s.OptionForPlatform("wii", "xenia", "vsync"));                                                                            // another emulator
        s.SetOptionForPlatform("wii", "dolphin", "vsync", "bogus");                                                                           // a choice that no longer exists
        Assert.Equal(OptionSource.Default, Get(EmulatorOptionPolicy.Resolve(s, Dolphin, EmulatorHost.Windows, "wii", 0), "vsync").Source);
    }

    // ------------------------------------------------------------------ the command line

    [Fact]
    public void The_command_line_gets_the_options_then_the_text_arguments_from_the_emulator_the_platform_and_the_game()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("wii", "dolphin", "widescreen", "on");
        s.SetOptionForGame(7, "dolphin", "resolution", "3x");
        s.SetExtraArgs("dolphin", "--emulator-wide");
        s.SetExtraArgsForPlatform("wii", "dolphin", "--platform-wide");
        s.SetExtraArgsForGame(7, "dolphin", "--this-game");

        string line = EmulatorOptionPolicy.BuildArguments(s, Dolphin, EmulatorHost.Windows, "wii", 7);
        // options in the order the emulator lists them (resolution before widescreen), then text from broad to narrow
        Assert.Equal("-C Graphics.Settings.InternalResolution=3 -C Graphics.Settings.wideScreenHack=True --emulator-wide --platform-wide --this-game", line);

        string other = EmulatorOptionPolicy.BuildArguments(s, Dolphin, EmulatorHost.Windows, "wii", 8);   // a game with nothing of its own
        Assert.Equal("-C Graphics.Settings.wideScreenHack=True --emulator-wide --platform-wide", other);

        Assert.Equal("", EmulatorOptionPolicy.BuildArguments(new AppSettings(), Dolphin, EmulatorHost.Windows, "wii", 7));
    }

    private LaunchContext Context(string platform, int romId) => new()
    {
        RomPath = Path.Combine(_root, "Game.rom"), InstallDir = _root, ExePath = Path.Combine(_root, "emu.exe"), PlatformSlug = platform,
        RomId = romId, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
    };

    [Fact]
    public void The_started_emulator_gets_the_settings_in_front_of_its_own_arguments_with_the_game_last()
    {
        AppSettings s = new();
        s.SetOptionForPlatform("3ds", "xenia", "vsync", "off");   // (any emulator will do: the rule is the same for all)
        s.SetOptionForPlatform("wii", "dolphin", "resolution", "2x");
        s.SetExtraArgsForGame(5, "dolphin", "-v");
        EmulatorManager manager = new(new AppPaths(_root), s);
        LaunchContext ctx = Context("wii", 5);

        ProcessStartInfo psi = manager.BuildStartInfo(Dolphin, ctx.ExePath, ctx);

        Assert.StartsWith("-C Graphics.Settings.InternalResolution=2 -v ", psi.Arguments);
        Assert.EndsWith(Dolphin.BuildArguments(ctx), psi.Arguments);
    }

    [Fact]
    public void An_emulator_with_no_settings_chosen_is_started_exactly_as_before()
    {
        EmulatorManager manager = new(new AppPaths(_root), new AppSettings());
        LaunchContext ctx = Context("wii", 5);
        Assert.Equal(Dolphin.BuildArguments(ctx), manager.BuildStartInfo(Dolphin, ctx.ExePath, ctx).Arguments);
    }

    // ------------------------------------------------------------------ saved with the settings

    [Fact]
    public void Everything_chosen_survives_a_restart()
    {
        string file = Path.Combine(_root, "settings.json");
        AppSettings s = new();
        s.SetOptionForPlatform("wii", "dolphin", "resolution", "2x");
        s.SetOptionForGame(7, "dolphin", "resolution", "4x");
        s.SetExtraArgsForPlatform("wii", "dolphin", "  --a   --b ");
        s.SetExtraArgsForGame(7, "dolphin", "-v");
        new SettingsStore(file).Save(s);

        AppSettings back = new SettingsStore(file).Load();
        Assert.Equal("2x", back.OptionForPlatform("wii", "dolphin", "resolution"));
        Assert.Equal("4x", back.OptionForGame(7, "dolphin", "resolution"));
        Assert.Equal("--a --b", back.ExtraArgsForPlatform("wii", "dolphin"));
        Assert.Equal("-v", back.ExtraArgsForGame(7, "dolphin"));
        Assert.Contains("OptionsByGame", CoreJson.SerializeIndented(back));

        back.SetExtraArgsForGame(7, "dolphin", "   ");
        Assert.Empty(back.ExtraArgsByGame);    // nothing left behind when it is cleared
    }
}
