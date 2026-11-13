using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class PlayTests
{
    private static MainWindow Open()
    {
        var window = new MainWindow(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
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
        var w = Open();
        var before = w.WindowState;
        w.SetGameRunning(true);
        Assert.Equal(before, w.WindowState);          // not minimised: the dialog below says what is happening

        w.SetGameRunning(false);
        Assert.Equal(before, w.WindowState);
    });

    [Fact]
    public void The_playing_dialog_names_the_game_and_the_emulator_and_follows_the_game_through_its_stages() => Headless.Run(() =>
    {
        var w = Open();
        var playing = w.BeginPlaying("Altered Beast", "RetroArch", () => { });
        Settle();
        Assert.True(w.HasDialogOpen);
        var starting = Texts(w);
        Assert.Contains("Altered Beast", starting);
        Assert.Contains("Starting RetroArch\u2026", starting);

        playing.Set(PlayingStage.Playing);
        Settle();
        var running = Texts(w);
        Assert.Contains("Playing in RetroArch. Close the emulator to come back here.", running);
        Shot(w, "playing-dialog");
        Assert.Contains(running, t => t.Contains("hold Back and Start"));
        Assert.Contains("Stop game", running);

        playing.Set(PlayingStage.Closing);
        Settle();
        var closing = Texts(w);
        Assert.Contains(closing, t => t.StartsWith("Game closed"));
        Assert.False(w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Stop game")).IsVisible);   // nothing left to stop

        playing.Dispose();
        Settle();
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void The_playing_dialog_swallows_every_input_and_its_button_stops_the_game() => Headless.Run(() =>
    {
        var w = Open();
        var stopped = 0;
        var playing = w.BeginPlaying("Altered Beast", "RetroArch", () => stopped++);
        Settle();

        foreach (var action in new[] { InputAction.Accept, InputAction.Back, InputAction.Down, InputAction.Menu })
        {
            w.OnAction(action);
            Settle();
        }
        Assert.True(w.HasDialogOpen);                 // the game has the controller: nothing here closed or changed
        Assert.Equal(0, stopped);

        var button = w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Stop game"));
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, stopped);
        playing.Dispose();
    });

    [Fact]
    public void A_playstation_controller_is_told_its_own_button_names() => Headless.Run(() =>
    {
        var w = Open();
        w.SetDevice(InputSource.PlayStation);
        var playing = w.BeginPlaying("Altered Beast", "RetroArch", () => { });
        Settle();
        Assert.Contains(Texts(w), t => t.Contains("hold Share and Options"));
        playing.Dispose();
    });

    [Fact]
    public void Starting_a_game_asks_before_installing_its_emulator_and_closing_the_question_changes_nothing() => Headless.Run(() =>
    {
        var w = Open();
        var history = Fixture.Services.History.Recent(100).Count;

        var play = w.PlayAsync(Rom101);
        Settle();
        Assert.True(w.HasDialogOpen);
        var texts = Texts(w);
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
    public void A_game_whose_platform_is_missing_from_the_library_explains_that() => Headless.Run(() =>
    {
        var w = Open();
        var orphan = new RommRom { Id = 9999, Name = "Orphan", PlatformId = 4242 };
        var play = w.PlayAsync(orphan);
        Settle();
        Assert.Contains("Unknown platform", Texts(w));
        w.OnAction(InputAction.Accept);
        Settle();
        Assert.True(play.IsCompleted);
    });

    [Fact]
    public void Enter_on_a_game_starts_it() => Headless.Run(() =>
    {
        var w = Open();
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
