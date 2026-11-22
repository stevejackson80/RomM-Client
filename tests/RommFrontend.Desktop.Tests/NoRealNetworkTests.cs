using RommFrontend.Core;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for no real network.</summary>
public sealed class NoRealNetworkTests
{
    [Fact]
    public async Task An_update_check_in_a_test_finds_nothing_without_asking_GitHub()
    {
        Assert.NotNull(UpdateFlow.DefaultCheck);
        Assert.Null(await UpdateFlow.DefaultCheck!(CancellationToken.None));
    }

    [Fact]
    public void A_window_that_checks_for_updates_is_told_there_is_nothing_new()
    {
        Headless.Run(() =>
        {
            AppServices svc = Fixture.Services;
            MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1200, Height = 800 };
            window.Show();
            _ = window.Updates.CheckAsync(askedByUser: true);   // from the menu: says so when there is nothing new
            for (int i = 0; i < 6; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            Assert.True(window.HasDialogOpen);                  // "You're up to date", not an offer to install a release
            window.OnAction(RommFrontend.Core.Input.InputAction.Back);
            window.Close();
        });
    }
}
