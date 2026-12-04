using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;
using RommFrontend.Core.Storage;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for play.</summary>
public sealed class PlayTests
{
    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Saves a picture when ROMM_SCREENSHOT_DIR is set (for looking at the result; asserts nothing).</summary>
    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    private static RommRom Rom101 => Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101);

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    [Fact]
    public void While_a_game_runs_the_window_stays_where_it_is_and_the_music_stops() => Headless.Run(() =>
    {
        MainWindow w = Open();
        WindowState before = w.WindowState;
        w.SetGameRunning(true);
        Assert.Equal(before, w.WindowState);          // not minimised: the dialog below says what is happening

        w.SetGameRunning(false);
        Assert.Equal(before, w.WindowState);
    });

    private static PlayingInfo Info() =>
        new("Road Rash II", "RetroArch \u00b7 Genesis Plus GX", ["Sega Genesis", "RetroArch \u00b7 Genesis Plus GX", "Resuming where you left off", "Saves sync to your server"], "4h 20m", "Yesterday");

    [Fact]
    public void The_playing_screen_shows_the_game_what_plays_it_and_its_history() => Headless.Run(() =>
    {
        MainWindow w = Open();
        PlayingDialog playing = w.BeginPlaying(Info(), () => { });
        Settle();
        Assert.True(w.HasDialogOpen);
        List<string> texts = Texts(w);
        Assert.Contains("Road Rash II", texts);
        Assert.Contains("Sega Genesis", texts);                                     // the chips
        Assert.Contains("RetroArch \u00b7 Genesis Plus GX", texts);
        Assert.Contains("Resuming where you left off", texts);
        Assert.Contains("Saves sync to your server", texts);
        Assert.Contains("4h 20m", texts);                                           // total played
        Assert.Contains("Yesterday", texts);                                        // last played
        Assert.Contains("This session", texts);
        Assert.Contains("Total played", texts);
        Assert.Contains("Last played", texts);
        Assert.Contains("R", texts);                                                // the letter tile, until a cover arrives
        playing.Dispose();
    });

    [Fact]
    public void The_stage_line_follows_the_game_from_starting_to_playing_to_saving() => Headless.Run(() =>
    {
        MainWindow w = Open();
        PlayingDialog playing = w.BeginPlaying(Info(), () => { });
        Settle();
        List<string> starting = Texts(w);
        Assert.Contains("Starting RetroArch \u00b7 Genesis Plus GX\u2026", starting);   // the heading and the first stage
        Assert.Contains("Saving progress", starting);
        Assert.Contains("\u2014", starting);                                        // no session time yet
        Shot(w, "playing-starting");

        playing.Set(PlayingStage.Playing);
        Settle();
        List<string> running = Texts(w);
        Assert.Contains("Now playing in RetroArch \u00b7 Genesis Plus GX", running);
        Assert.Contains("RetroArch \u00b7 Genesis Plus GX started", running);
        Assert.Contains("Playing", running);
        Assert.Contains("0:00", running);                                           // the session clock has started
        Assert.Contains("To close the game from your controller, hold", running);   // with the two buttons drawn beside it
        Assert.Contains("Stop game", running);
        Shot(w, "playing-playing");

        playing.Set(PlayingStage.Closing);
        playing.SetDetail("Sending your progress to the server\u2026");
        Settle();
        List<string> closing = Texts(w);
        Assert.Contains("Game closed", closing);
        Assert.Contains("RetroArch \u00b7 Genesis Plus GX closed", closing);
        Assert.Contains(closing, t => t.StartsWith("Played "));
        Assert.Contains("Sending your progress to the server\u2026", closing);
        Assert.False(w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Stop game")).IsVisible);   // nothing left to stop
        Shot(w, "playing-saving");

        playing.Dispose();
        Settle();
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void The_wording_and_the_clock_are_what_the_stages_say() => Headless.Run(() =>
    {
        Assert.Equal("0:00", PlayingDialog.Clock(TimeSpan.Zero));
        Assert.Equal("12:34", PlayingDialog.Clock(new TimeSpan(0, 12, 34)));
        Assert.Equal("1:02:03", PlayingDialog.Clock(new TimeSpan(1, 2, 3)));

        IReadOnlyList<(PlayingDialog.StageState State, string Text)> line = PlayingDialog.StageLine(PlayingStage.Playing, "Dolphin", "", "");
        Assert.Equal([PlayingDialog.StageState.Done, PlayingDialog.StageState.Active, PlayingDialog.StageState.Pending], line.Select(l => l.State));
        Assert.Equal(["Dolphin started", "Playing", "Saving progress"], line.Select(l => l.Text));
        IReadOnlyList<(PlayingDialog.StageState State, string Text)> saving = PlayingDialog.StageLine(PlayingStage.Closing, "Dolphin", "", "12 min");
        Assert.Equal([PlayingDialog.StageState.Done, PlayingDialog.StageState.Done, PlayingDialog.StageState.Active], saving.Select(l => l.State));
        Assert.Equal("Played 12 min", saving[1].Text);
        Assert.Equal("Saving progress\u2026", saving[2].Text);                       // until something more specific is said
        Assert.Equal("Game closed", PlayingDialog.Heading(PlayingStage.Closing, "Dolphin"));
        Assert.Equal(("Share", "Options"), PlayingDialog.KeyNames(InputSource.PlayStation));
        Assert.Equal(("Back", "Start"), PlayingDialog.KeyNames(InputSource.Xbox));
    });

    [Fact]
    public void The_two_buttons_that_close_a_game_are_drawn_as_the_pads_buttons_not_as_keycaps_with_their_names() => Headless.Run(() =>
    {
        foreach (InputSource device in new[] { InputSource.KeyboardMouse, InputSource.Xbox, InputSource.PlayStation, InputSource.Nintendo })
        {
            Control first = RommFrontend.Desktop.Ui.HintBar.QuitButton(device, second: false);
            Control second = RommFrontend.Desktop.Ui.HintBar.QuitButton(device, second: true);
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.NotSame(first, second);
        }

        MainWindow w = Open();
        w.SetDevice(InputSource.Xbox);
        PlayingDialog playing = w.BeginPlaying(Info(), () => { });
        Settle();
        List<string> texts = Texts(w);
        Assert.Contains("To close the game from your controller, hold", texts);
        Assert.DoesNotContain("Back", texts);      // no keycap saying "Back" or "Start": the buttons are pictures
        Assert.DoesNotContain("Start", texts);
        playing.Dispose();
    });

    [Fact]
    public void The_playing_screen_fills_the_window_and_swallows_every_input_and_its_button_stops_the_game() => Headless.Run(() =>
    {
        MainWindow w = Open();
        int stopped = 0;
        PlayingDialog playing = w.BeginPlaying(Info(), () => stopped++);
        Settle();
        Assert.True(playing.Bounds.Width >= w.Bounds.Width - 2 && playing.Bounds.Height >= w.Bounds.Height - 2, "the screen covers the whole window");

        foreach (InputAction action in new[] { InputAction.Accept, InputAction.Back, InputAction.Down, InputAction.Menu })
        {
            w.OnAction(action);
            Settle();
        }
        Assert.True(w.HasDialogOpen);                 // the game has the controller: nothing here closed or changed
        Assert.Equal(0, stopped);

        Button button = w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Stop game"));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, stopped);
        playing.Dispose();
    });

    [Fact]
    public void A_playstation_controller_is_told_its_own_button_names() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.SetDevice(InputSource.PlayStation);
        PlayingDialog playing = w.BeginPlaying(Info(), () => { });
        Settle();
        List<string> texts = Texts(w);
        Assert.Contains("SHARE", texts);        // drawn as the pad's Share and Options buttons
        Assert.Contains("OPTIONS", texts);
        Assert.DoesNotContain("Start", texts);
        playing.Dispose();
    });

    [Fact]
    public void A_cover_replaces_the_letter_tile_when_it_arrives() => Headless.Run(() =>
    {
        MainWindow w = Open();
        PlayingDialog playing = w.BeginPlaying(Info(), () => { });
        Settle();
        Image image = w.GetVisualDescendants().OfType<PlayingDialog>().Single().GetVisualDescendants().OfType<Avalonia.Controls.Image>().Single();
        Assert.False(image.IsVisible);

        playing.SetCover(new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(4, 4), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul));
        Settle();
        Assert.True(image.IsVisible);
        playing.SetCover(null);
        Settle();
        Assert.False(image.IsVisible);                                              // no cover: back to the tile
        playing.Dispose();
    });

    [Fact]
    public void Starting_a_game_asks_before_installing_its_emulator_and_closing_the_question_changes_nothing() => Headless.Run(() =>
    {
        MainWindow w = Open();
        int history = Fixture.Services.History.Recent(100).Count;

        Task play = w.PlayAsync(Rom101);
        Settle();
        Assert.True(w.HasDialogOpen);
        List<string> texts = Texts(w);
        Assert.Contains("Emulator required", texts);      // Genesis needs RetroArch, which isn't installed in the test setup (on either system)
        Assert.Contains("Install", texts);

        w.OnAction(InputAction.Back);
        Settle();
        Assert.True(play.IsCompleted);
        Assert.False(w.HasDialogOpen);
        Assert.Equal(history, Fixture.Services.History.Recent(100).Count);    // nothing was launched or recorded
        Assert.Equal(WindowState.Normal, w.WindowState);
    });

    [Fact]
    public void The_first_game_on_a_platform_with_the_emulators_own_controls_says_so_once() => Headless.Run(() =>
    {
        MainWindow w = Open();
        AppSettings settings = Fixture.Services.Settings;
        RommPlatform genesis = Fixture.Services.Library.Current!.Platforms.First(p => p.Slug == "genesis");
        EmulatorRequirement req = Fixture.Services.Emulators.GetRequirement("genesis")!;
        try
        {
            settings.ControllerModes.Clear();
            settings.ControllerHintShown.Clear();

            Task first = w.Play.TellAboutControlsAsync(genesis, req);
            Settle();
            Assert.True(w.HasDialogOpen);
            List<string> texts = Texts(w);
            Assert.Contains("Controls", texts);
            Assert.Contains(texts, t => t.Contains("own controller settings") && t.Contains("choose Custom"));
            w.OnAction(InputAction.Accept);
            Settle();
            Assert.True(first.IsCompleted);
            Assert.True(settings.ControllerHintSeen("genesis"));

            Task again = w.Play.TellAboutControlsAsync(genesis, req);                  // the second game: nothing to say
            Settle();
            Assert.True(again.IsCompleted);
            Assert.False(w.HasDialogOpen);

            settings.ControllerHintShown.Clear();
            settings.SetControllerMode("genesis", RommFrontend.Core.Controllers.ControllerMode.Custom);
            Task custom = w.Play.TellAboutControlsAsync(genesis, req);                  // Custom: the app sets the pad up, so no note
            Settle();
            Assert.True(custom.IsCompleted);
            Assert.False(w.HasDialogOpen);
        }
        finally { settings.ControllerModes.Clear(); settings.ControllerHintShown.Clear(); }
    });
    [Fact]
    public void Every_emulator_says_it_is_using_its_own_controls_the_first_time_a_platform_is_played() => Headless.Run(() =>
    {
        MainWindow w = Open();
        AppSettings settings = Fixture.Services.Settings;
        List<string> checkedPlatforms = new();
        try
        {
            settings.ControllerModes.Clear();
            settings.ControllerHintShown.Clear();
            List<string> platforms = RommFrontend.Core.Emulators.EmulatorCatalog.All.SelectMany(e => e.Platforms).Distinct().OrderBy(p => p).ToList();
            foreach (string? slug in platforms)
            {
                EmulatorRequirement? req = Fixture.Services.Emulators.GetRequirement(slug);
                if (req is null) continue;                                   // no emulator for it on this system (Linux has fewer)
                RommPlatform platform = new() { Id = 5000 + checkedPlatforms.Count, Slug = slug, Name = "Platform " + slug };

                Task first = w.Play.TellAboutControlsAsync(platform, req);
                Settle();
                Assert.True(w.HasDialogOpen, $"{slug} ({req.Emulator.Name}): no note on the first game");
                Assert.Contains(Texts(w), t => t.Contains("Platform " + slug + " games are using " + req.Emulator.Name + "'s own controller settings"));
                w.OnAction(InputAction.Accept);
                Settle();
                Assert.True(first.IsCompleted);

                Task again = w.Play.TellAboutControlsAsync(platform, req);    // the second game on it: nothing to say
                Settle();
                Assert.True(again.IsCompleted);
                Assert.False(w.HasDialogOpen, $"{slug}: the note came up twice");
                checkedPlatforms.Add(slug);
            }
            // Every platform RetroArch plays, and every standalone emulator, was covered.
            Assert.All(RommFrontend.Core.Emulators.PlatformCatalog.RetroArchCoreOptions.Keys, k => Assert.Contains(k, checkedPlatforms));
            List<string> emulatorsSeen = checkedPlatforms.Select(s => Fixture.Services.Emulators.GetRequirement(s)!.Emulator.Id).Distinct().ToList();
            Assert.Contains("retroarch", emulatorsSeen);
            Assert.True(emulatorsSeen.Count >= 2);
        }
        finally { settings.ControllerModes.Clear(); settings.ControllerHintShown.Clear(); }
    });

    [Fact]
    public void The_app_sets_controls_up_for_every_emulator_in_the_catalog()
    {
        // The note about the emulator's own controls (and the Controls switch) apply to every emulator it can play with.
        Assert.All(RommFrontend.Core.Emulators.EmulatorCatalog.All, e => Assert.True(RommFrontend.Core.Controllers.ControllerSupport.Uses(e.Id), e.Id));
        Assert.False(RommFrontend.Core.Controllers.ControllerSupport.Uses("no-such-emulator"));
    }

    [Fact]
    public void A_game_file_the_chosen_core_cannot_open_is_not_started_and_says_why() => Headless.Run(() =>
    {
        // Genesis Plus GX starts a .sc (SC-3000) file as a Mega Drive, so it is refused with a message instead.
        AppSettings settings = Fixture.Services.Settings;
        RommPlatform genesis = Fixture.Services.Library.Current!.Platforms.First(p => p.Slug == "genesis");
        RommRom sc = new() { Id = 9998, Name = "Space Invaders", PlatformId = genesis.Id, FsName = "Space Invaders.SC" };
        settings.SetEmulatorForGame(sc.Id, "retroarch/genesis_plus_gx_libretro");
        try
        {
            MainWindow w = Open();
            int history = Fixture.Services.History.Recent(100).Count;
            Task play = w.PlayAsync(sc);
            Settle();
            Assert.Contains("Genesis Plus GX can't open Space Invaders.SC. Choose another emulator in the game's options.", Texts(w));
            w.OnAction(InputAction.Accept);
            Settle();
            Assert.True(play.IsCompleted);
            Assert.Equal(history, Fixture.Services.History.Recent(100).Count);    // nothing was launched
        }
        finally { settings.SetEmulatorForGame(sc.Id, null); }
    });

    [Fact]
    public void A_core_is_only_refused_the_files_it_cannot_open()
    {
        Assert.True(PlatformCatalog.CannotOpen("genesis_plus_gx_libretro", "Space Invaders.SC"));
        Assert.False(PlatformCatalog.CannotOpen("genesis_plus_gx_libretro", "Zaxxon.sg"));
        Assert.False(PlatformCatalog.CannotOpen("picodrive_libretro", "Space Invaders.sc"));
        Assert.False(PlatformCatalog.CannotOpen(null, "Space Invaders.sc"));
    }

    [Fact]
    public void A_game_whose_platform_is_missing_from_the_library_explains_that() => Headless.Run(() =>
    {
        MainWindow w = Open();
        RommRom orphan = new() { Id = 9999, Name = "Orphan", PlatformId = 4242 };
        Task play = w.PlayAsync(orphan);
        Settle();
        Assert.Contains("Unknown platform", Texts(w));
        w.OnAction(InputAction.Accept);
        Settle();
        Assert.True(play.IsCompleted);
    });

    [Fact]
    public void Enter_on_a_game_starts_it() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.ShowTab(1);
        Settle();
        w.OnAction(InputAction.Accept);       // open the first platform
        Settle();
        w.OnAction(InputAction.Accept);       // Play the selected game
        Settle();
        Assert.True(w.HasDialogOpen);         // the install question (or the "not on this system" note)
        w.OnAction(InputAction.Back);
        Settle();
        Assert.False(w.HasDialogOpen);
    });
}
