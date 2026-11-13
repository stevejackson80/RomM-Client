using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class GameDownloadTests
{
    private static MainWindow OpenGenesisGames()
    {
        var window = new MainWindow(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Press(window, InputAction.Right, InputAction.Right, InputAction.Accept);   // Sega Genesis (after Nintendo's two), then its games: Altered Beast first
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    [Fact]
    public void A_game_that_is_not_downloaded_offers_to_download_it_from_its_options() => Headless.Run(() =>
    {
        var w = OpenGenesisGames();
        Press(w, InputAction.Options);
        var menu = Texts(w);
        Assert.Contains("Download game", menu);
        Assert.DoesNotContain("Remove downloaded game", menu);
        Assert.DoesNotContain("Delete local save", menu);
        Press(w, InputAction.Back);
    });

    [Fact]
    public void A_download_that_fails_says_why_and_leaves_the_game_not_downloaded() => Headless.Run(() =>
    {
        var w = OpenGenesisGames();
        Press(w, InputAction.Options);
        for (var i = 0; i < 10; i++) Press(w, InputAction.Down);   // six progress rows, the emulator, resume point, options, arguments, then the download
        Press(w, InputAction.Accept);

        // The test server does not exist, so the download cannot start; the message appears once the attempt has failed.
        var until = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < until && !Texts(w).Contains("Couldn't download the game")) { Settle(); Thread.Sleep(50); }
        Assert.Contains("Couldn't download the game", Texts(w));

        Press(w, InputAction.Accept);                              // OK
        Assert.False(Fixture.Services.Cache.IsRomCached(Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101)));
        Assert.DoesNotContain("Couldn't download the game", Texts(w));
    });
}
