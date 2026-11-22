using System.Runtime.CompilerServices;
using RommFrontend.Core;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Keeps the tests off the real internet. A window that checks for updates would ask the real releases list, and whenever a release newer
/// than the test build was out it covered the screen with its question, so tests failed at random after each release (twice so far).
/// </summary>
internal static class NoRealNetwork
{
    [ModuleInitializer]
    internal static void Init() => UpdateFlow.DefaultCheck = _ => Task.FromResult<UpdateInfo?>(null);
}

public sealed class CollectionsProblemTextTests
{
    [Fact]
    public void An_empty_Collections_page_says_why_when_the_server_refused_instead_of_asking_for_a_sync()
    {
        string text = RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: false, problem: "RomM refused (403).");
        Assert.Contains("could not be loaded", text);
        Assert.Contains("RomM refused (403).", text);
        Assert.DoesNotContain("No collections yet", text);
        Assert.StartsWith("No collections yet", RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: false));
        Assert.StartsWith("Syncing", RommFrontend.Desktop.Ui.EmptyLibraryText.Collections(RommFrontend.Core.Input.InputSource.Xbox, syncing: true, problem: "x"));
    }
}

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
