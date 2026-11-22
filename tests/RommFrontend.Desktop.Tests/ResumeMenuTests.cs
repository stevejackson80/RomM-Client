using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for resume menu.</summary>
public sealed class ResumeMenuTests
{
    private static MainWindow Open(int tab)
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(tab);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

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

    // ------------------------------------------------------------------ the helper

    [Fact]
    public void The_choices_are_listed_in_the_order_they_map_back_with_the_current_one_ticked()
    {
        Assert.Equal([ResumeChoice.Default, ResumeChoice.On, ResumeChoice.Off], ResumeMenu.Choices);
        foreach (ResumeChoice current in ResumeMenu.Choices)
        {
            IReadOnlyList<MenuEntry> platform = ResumeMenu.PlatformChoices(current);
            IReadOnlyList<MenuEntry> game = ResumeMenu.GameChoices(current, new ResumeStatus(true, true, ResumeSource.Default, "x"));
            Assert.Equal(3, platform.Count);
            Assert.Single(platform, e => e.Icon == "check");
            Assert.Equal("check", platform[Array.IndexOf(ResumeMenu.Choices, current)].Icon);
            Assert.Equal("check", game[Array.IndexOf(ResumeMenu.Choices, current)].Icon);
        }
    }

    [Fact]
    public void Values_say_what_will_happen_and_where_it_came_from()
    {
        ResumeStatus on = new(true, true, ResumeSource.Default, "x");
        ResumeStatus fromPlatform = new(true, false, ResumeSource.Platform, "x");
        ResumeStatus none = new(false, false, ResumeSource.Unavailable, "why");

        Assert.Equal("On", ResumeMenu.GameValue(on));
        Assert.Equal("Off (platform setting)", ResumeMenu.GameValue(fromPlatform));
        Assert.Equal("Not available", ResumeMenu.GameValue(none));
        Assert.Equal("On (default)", ResumeMenu.PlatformValue(on, ResumeChoice.Default));
        Assert.Equal("Off", ResumeMenu.PlatformValue(fromPlatform, ResumeChoice.Off));
        Assert.Equal("Not available", ResumeMenu.PlatformValue(none, ResumeChoice.On));
        Assert.Contains("why", ResumeMenu.WhyNot(none));
        Assert.Contains("always", ResumeMenu.WhyNot(none));     // the game's own saves are mentioned
    }

    // ------------------------------------------------------------------ a platform's options

    [Fact]
    public void A_platform_can_turn_resume_off_and_back_to_the_default() => Headless.Run(() =>
    {
        try
        {
            MainWindow w = Open(1);                                   // the platforms page
            Press(w, InputAction.Right, InputAction.Right);    // Sega Genesis (after Nintendo's two)
            Press(w, InputAction.Options);
            List<string> menu = Texts(w);
            Assert.Contains("Sega Genesis · emulators", menu);
            Assert.Contains("Resume points", menu);
            Assert.Contains("On (default)", menu);              // RetroArch can do it, so it is on unless told otherwise

            Shot(w, "resume-platform-options");
            Press(w, InputAction.Accept);                      // Resume points (the first row)
            Assert.Contains("Default (on where supported)", Texts(w));
            Shot(w, "resume-platform-choices");
            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);   // Off
            Assert.Equal(ResumeChoice.Off, Settings.ResumeForPlatform("genesis"));
            Assert.Contains("Off", Texts(w));                   // the options menu shows the new value

            Press(w, InputAction.Accept, InputAction.Accept);   // back to Default (the first choice)
            Assert.Equal(ResumeChoice.Default, Settings.ResumeForPlatform("genesis"));
        }
        finally { Settings.SetResumeForPlatform("genesis", ResumeChoice.Default); }
    });

    [Fact]
    public void A_platform_whose_emulator_cannot_do_it_says_why_instead_of_offering_the_choice() => Headless.Run(() =>
    {
        try
        {
            MainWindow w = Open(1);
            // Nintendo Wii (the first platform), played with Dolphin, which cannot save a state when it closes
            Press(w, InputAction.Options);
            Assert.Contains("Not available", Texts(w));

            Press(w, InputAction.Accept);                      // Resume points
            List<string> dialog = Texts(w);
            Shot(w, "resume-unavailable");
            Assert.Contains("Resume points aren't available", dialog);
            Assert.Contains(dialog, t => t.Contains("Dolphin can load a save state"));
            Assert.Contains(dialog, t => t.Contains("always kept and synced"));
            Assert.DoesNotContain("Default (on where supported)", dialog);   // no choices were offered
            Assert.Equal(ResumeChoice.Default, Settings.ResumeForPlatform("wii"));
        }
        finally { Settings.SetResumeForPlatform("wii", ResumeChoice.Default); }
    });

    // ------------------------------------------------------------------ a game's options

    [Fact]
    public void A_game_can_decide_for_itself_and_that_beats_its_platform() => Headless.Run(() =>
    {
        try
        {
            Settings.SetResumeForPlatform("genesis", ResumeChoice.Off);
            MainWindow w = Open(1);
            Press(w, InputAction.Right, InputAction.Right);      // Sega Genesis (after Nintendo's two)
            Press(w, InputAction.Accept);                        // its games: Altered Beast is selected
            Press(w, InputAction.Options);
            List<string> menu = Texts(w);
            Assert.Contains("Resume point", menu);
            Assert.Contains("Off (platform setting)", menu);    // it follows the platform for now
            Shot(w, "resume-game-options");

            for (int i = 0; i < 7; i++) Press(w, InputAction.Down);   // past the six progress rows and the emulator
            Press(w, InputAction.Accept);
            Assert.Contains("Same as the platform (off)", Texts(w));
            Press(w, InputAction.Down, InputAction.Accept);      // On, for this game only
            Assert.Equal(ResumeChoice.On, Settings.ResumeForGame(101));
            Assert.Equal(ResumeChoice.Off, Settings.ResumeForPlatform("genesis"));   // the platform is untouched
            Assert.Contains("On", Texts(w));
        }
        finally
        {
            Settings.SetResumeForGame(101, ResumeChoice.Default);
            Settings.SetResumeForPlatform("genesis", ResumeChoice.Default);
        }
    });

    [Fact]
    public void A_game_whose_emulator_cannot_do_it_explains_why_when_the_row_is_chosen() => Headless.Run(() =>
    {
        try
        {
            MainWindow w = Open(1);
            Press(w, InputAction.Accept);                        // Nintendo Wii (the first platform): Wii Sports
            Press(w, InputAction.Options);
            Assert.Contains("Not available", Texts(w));

            for (int i = 0; i < 7; i++) Press(w, InputAction.Down);   // six progress rows, the emulator, then the resume point
            Press(w, InputAction.Accept);
            List<string> dialog = Texts(w);
            Assert.Contains("Resume point isn't available", dialog);
            Assert.Contains(dialog, t => t.Contains("Dolphin"));
            Assert.DoesNotContain(dialog, t => t.StartsWith("Same as the platform"));
            Assert.Equal(ResumeChoice.Default, Settings.ResumeForGame(301));
        }
        finally { Settings.SetResumeForGame(301, ResumeChoice.Default); }
    });
}
