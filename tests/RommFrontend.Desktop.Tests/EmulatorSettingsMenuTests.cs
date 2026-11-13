using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class EmulatorSettingsMenuTests
{
    private static MainWindow Open(int tab)
    {
        var window = new MainWindow(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(tab);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>()
            .Select(t => !string.IsNullOrEmpty(t.Text) ? t.Text : string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []))   // the keyboard draws its text as runs
            .Where(t => !string.IsNullOrEmpty(t)).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    private static void Down(MainWindow w, int times) { for (var i = 0; i < times; i++) Press(w, InputAction.Down); }

    /// <summary>Saves a picture when ROMM_SCREENSHOT_DIR is set (for looking at the result; asserts nothing).</summary>
    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618   // the replacement overload needs encoder options that are not worth setting up for a test picture
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

    private static EmulatorDefinition Dolphin => EmulatorCatalog.ById("dolphin")!;

    private static void Clean()
    {
        Settings.EmulatorOverrides.Remove("genesis");
        Settings.OptionsByPlatform.Clear();
        Settings.OptionsByGame.Clear();
        Settings.ExtraArgsByPlatform.Clear();
        Settings.ExtraArgsByGame.Clear();
    }

    private static ResolvedOption Resolved(string option, int romId) =>
        EmulatorOptionPolicy.Resolve(Settings, Dolphin, EmulatorHost.Windows, "genesis", romId).Single(r => r.Option.Id == option);

    // ------------------------------------------------------------------ the wording

    [Fact]
    public void A_game_row_says_where_its_value_came_from_and_where_it_differs_from_the_platform()
    {
        try
        {
            Clean();
            Assert.Equal("Default: 1x (native)", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));   // the emulator's default is named

            Settings.SetOptionForPlatform("genesis", "dolphin", "resolution", "2x");
            Assert.Equal("2x · from the platform", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));
            Assert.Equal("2x", EmulatorSettingsMenu.Value(Resolved("resolution", 0), forGame: false));     // the platform's own view

            Settings.SetOptionForGame(101, "dolphin", "resolution", "4x");
            Assert.Equal("4x · this game (platform: 2x)", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));

            Settings.SetOptionForGame(101, "dolphin", "resolution", "2x");
            Assert.Equal("2x · this game (same as the platform)", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));

            Settings.SetOptionForPlatform("genesis", "dolphin", "resolution", null);
            Assert.Equal("2x · this game (default: 1x (native))", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));

            Settings.SetOptionForGame(101, "dolphin", "resolution", "1x");
            Assert.Equal("1x (native) · this game (same as the default)", EmulatorSettingsMenu.Value(Resolved("resolution", 101), forGame: true));

            // an option whose default isn't known says only "Default"
            Assert.Equal("Default", EmulatorSettingsMenu.Value(Resolved("backend", 101), forGame: true));
        }
        finally { Clean(); }
    }

    [Fact]
    public void The_summary_counts_what_is_set_and_where()
    {
        try
        {
            Clean();
            var all = () => EmulatorOptionPolicy.Resolve(Settings, Dolphin, EmulatorHost.Windows, "genesis", 101);
            Assert.Equal("All default", EmulatorSettingsMenu.Summary(all(), forGame: true));

            Settings.SetOptionForPlatform("genesis", "dolphin", "vsync", "on");
            Settings.SetOptionForPlatform("genesis", "dolphin", "dualcore", "on");
            Assert.Equal("2 set", EmulatorSettingsMenu.Summary(all(), forGame: false));
            Assert.Equal("2 from the platform", EmulatorSettingsMenu.Summary(all(), forGame: true));

            Settings.SetOptionForGame(101, "dolphin", "vsync", "off");
            Assert.Equal("1 for this game, 1 from the platform", EmulatorSettingsMenu.Summary(all(), forGame: true));
        }
        finally { Clean(); }
    }

    [Fact]
    public void A_games_choices_start_with_following_the_platform_and_tick_the_current_one()
    {
        try
        {
            Clean();
            Settings.SetOptionForPlatform("genesis", "dolphin", "vsync", "on");
            var follow = EmulatorSettingsMenu.Choices(Resolved("vsync", 101), EmulatorHost.Windows, forGame: true);
            Assert.Equal("Same as the platform (On)", follow[0].Label);
            Assert.Equal("check", follow[0].Icon);                      // not chosen for this game: it follows
            Assert.Equal(["On", "Off · default"], follow.Skip(1).Select(e => e.Label));   // the emulator's own default is marked

            Settings.SetOptionForGame(101, "dolphin", "vsync", "off");
            var own = EmulatorSettingsMenu.Choices(Resolved("vsync", 101), EmulatorHost.Windows, forGame: true);
            Assert.Equal("play", own[0].Icon);
            Assert.Equal("check", own[2].Icon);                         // Off is ticked

            var platform = EmulatorSettingsMenu.Choices(Resolved("vsync", 0), EmulatorHost.Windows, forGame: false);
            Assert.Equal("Default: Off", platform[0].Label);                             // and named in place of the bare "Default"
            Assert.Equal("check", platform[1].Icon);                    // the platform chose On
        }
        finally { Clean(); }
    }

    [Fact]
    public void Text_arguments_show_the_games_own_next_to_what_it_inherits()
    {
        Assert.Equal("None", EmulatorSettingsMenu.TextValue("", "", forGame: false));
        Assert.Equal("--a", EmulatorSettingsMenu.TextValue("--a", "", forGame: false));
        Assert.Equal("None", EmulatorSettingsMenu.TextValue("", "", forGame: true));
        Assert.Equal("--a · from the platform", EmulatorSettingsMenu.TextValue("--a", "", forGame: true));
        Assert.Equal("--b · this game", EmulatorSettingsMenu.TextValue("", "--b", forGame: true));
        Assert.Equal("--b · this game (platform: --a)", EmulatorSettingsMenu.TextValue("--a", "--b", forGame: true));
    }

    // ------------------------------------------------------------------ through the screens

    [Fact]
    public void A_platform_chooses_an_option_through_the_menus() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.EmulatorOverrides["genesis"] = "dolphin";
            var w = Open(1);                                          // the platforms page, Sega Genesis selected
            Press(w, InputAction.Options);
            var menu = Texts(w);
            Assert.Contains("Emulator options", menu);
            Assert.Contains("All default", menu);
            Assert.Contains("Extra arguments", menu);

            Down(w, 2);                                               // Emulator, Resume points, Emulator options
            Press(w, InputAction.Accept);
            var options = Texts(w);
            Assert.Contains("Internal resolution", options);
            Assert.Contains("Widescreen hack", options);
            Assert.Contains("Dual core", options);

            Press(w, InputAction.Accept);                             // Internal resolution
            Assert.Contains("Default: 1x (native)", Texts(w));
            Down(w, 3);                                               // Default, Auto, 1x, then 2x
            Press(w, InputAction.Accept);

            Assert.Equal("2x", Settings.OptionForPlatform("genesis", "dolphin", "resolution"));
            Assert.Contains("2x", Texts(w));                          // back on the list, which now shows it
        }
        finally { Clean(); }
    });

    [Fact]
    public void A_game_shows_what_it_inherits_and_can_differ_from_its_platform() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.EmulatorOverrides["genesis"] = "dolphin";
            Settings.SetOptionForPlatform("genesis", "dolphin", "resolution", "2x");
            var w = Open(1);
            Press(w, InputAction.Accept);                             // Sega Genesis: Altered Beast is selected
            Press(w, InputAction.Options);
            var menu = Texts(w);
            Assert.Contains("Emulator options", menu);
            Assert.Contains("1 from the platform", menu);             // it inherits the platform's choice
            Shot(w, "emulator-settings-game-options");

            Down(w, 7);                                               // six progress rows, Resume point, then Emulator options
            Press(w, InputAction.Accept);
            var options = Texts(w);
            Assert.Contains("2x · from the platform", options);   // the inherited value is shown as inherited
            Shot(w, "emulator-settings-game-list");

            Press(w, InputAction.Accept);                             // Internal resolution
            Assert.Contains("Same as the platform (2x)", Texts(w));
            Shot(w, "emulator-settings-game-choices");
            Down(w, 5);                                               // Same as the platform, Auto, 1x, 2x, 3x, then 4x
            Press(w, InputAction.Accept);

            Assert.Equal("4x", Settings.OptionForGame(101, "dolphin", "resolution"));
            Assert.Equal("2x", Settings.OptionForPlatform("genesis", "dolphin", "resolution"));   // the platform is untouched
            Assert.Contains("4x · this game (platform: 2x)", Texts(w));                      // and the difference is shown
            Shot(w, "emulator-settings-game-differs");
        }
        finally { Clean(); }
    });

    [Fact]
    public void Text_arguments_can_be_set_for_a_game_and_open_the_keyboard_with_its_own_text() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.EmulatorOverrides["genesis"] = "dolphin";
            Settings.SetExtraArgsForPlatform("genesis", "dolphin", "--platform-wide");
            Settings.SetExtraArgsForGame(101, "dolphin", "--just-this -C Graphics.Settings.InternalResolution=3 -C Dolphin.Core.OverclockEnable=True -C Dolphin.Core.Overclock=1.5 --video_backend=Vulkan");
            var w = Open(1);
            Press(w, InputAction.Accept);
            Press(w, InputAction.Options);
            Assert.Contains(Texts(w), t => t.StartsWith("--just-this") && t.Contains("this game (platform: --platform-wide)"));

            Down(w, 8);                                               // ... Emulator options, then Extra arguments
            Press(w, InputAction.Accept);
            var keyboard = Texts(w);
            Assert.Contains(keyboard, t => t.StartsWith("Extra arguments for Dolphin"));
            Assert.Contains(keyboard, t => t.Contains("--just-this"));        // the game's own text, not the platform's
            Shot(w, "emulator-settings-keyboard-long");
            Assert.DoesNotContain(keyboard, t => t.Contains("--platform-wide"));
        }
        finally { Clean(); }
    });

    [Fact]
    public void An_emulator_with_no_switches_still_offers_text_arguments_and_no_empty_options_list() => Headless.Run(() =>
    {
        try
        {
            Clean();
            Settings.EmulatorOverrides["genesis"] = "melonds";
            var w = Open(1);
            Press(w, InputAction.Options);
            var menu = Texts(w);
            Assert.DoesNotContain("Emulator options", menu);
            Assert.Contains("Extra arguments", menu);
        }
        finally { Clean(); }
    });
}
