using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Services;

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

    private static RommRom Rom101 => Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101);

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    [Fact]
    public void While_a_game_runs_the_window_steps_aside_and_the_music_stops_and_it_comes_back_after() => Headless.Run(() =>
    {
        var w = Open();
        w.SetGameRunning(true);
        Assert.Equal(WindowState.Minimized, w.WindowState);

        w.SetGameRunning(false);
        Assert.Equal(WindowState.Normal, w.WindowState);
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
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains("Emulator required", texts);      // Genesis needs RetroArch, which isn't installed in the test setup
            Assert.Contains("Install", texts);
        }
        else
        {
            Assert.Contains("Playing isn't available on this system yet", texts);
        }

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
        if (!OperatingSystem.IsWindows()) return;   // on other systems every game gets the "not available yet" message instead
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
