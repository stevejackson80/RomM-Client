using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for game download.</summary>
public sealed class GameDownloadTests
{
    private static MainWindow OpenGenesisGames()
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Press(window, InputAction.Right, InputAction.Right, InputAction.Accept);   // Sega Genesis (after Nintendo's two), then its games: Altered Beast first
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 6; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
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

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static MenuPanel OpenOptionsInWindowOfHeight(double height, out MainWindow window)
    {
        window = OpenGenesisGames();
        window.Height = height;
        Settle();
        Press(window, InputAction.Options);
        return window.GetVisualDescendants().OfType<MenuPanel>().Single();
    }

    [Fact]
    public void On_a_short_window_the_options_list_scrolls_instead_of_running_under_the_hints() => Headless.Run(() =>
    {
        MenuPanel menu = OpenOptionsInWindowOfHeight(560, out MainWindow? w);
        ScrollViewer scroll = menu.Scroller;
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "the rows do not fit, so the list has to scroll");

        for (int i = 0; i < 40; i++) Press(w, InputAction.Down);   // to the last row
        Settle();
        Border row = menu.HighlightedRow;
        double top = row.TranslatePoint(new Avalonia.Point(0, 0), scroll)!.Value.Y;
        Assert.True(top >= -1 && top + row.Bounds.Height <= scroll.Viewport.Height + 1,
            $"the highlighted row ({top:0}..{top + row.Bounds.Height:0}) is within the list's visible area (0..{scroll.Viewport.Height:0})");
        Assert.True(scroll.Offset.Y > 0);
        Shot(w, "options-short-window");

        for (int i = 0; i < 40; i++) Press(w, InputAction.Up);     // and back to the first
        Settle();
        Assert.Equal(0, scroll.Offset.Y);
    });

    [Fact]
    public void On_a_tall_window_the_options_list_needs_no_scrolling() => Headless.Run(() =>
    {
        MenuPanel menu = OpenOptionsInWindowOfHeight(1400, out _);
        Assert.True(menu.Scroller.Extent.Height <= menu.Scroller.Viewport.Height + 1);
    });

    [Fact]
    public void Game_updates_are_only_offered_for_games_an_emulator_can_update() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        Press(w, InputAction.Options);
        Assert.DoesNotContain("Game updates", Texts(w));   // a Mega Drive game has none; only PlayStation 3 (RPCS3) does so far
    });

    [Fact]
    public void A_game_that_is_not_downloaded_offers_to_download_it_from_its_options() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        Press(w, InputAction.Options);
        List<string> menu = Texts(w);
        Assert.Contains("Download game", menu);
        Assert.DoesNotContain("Remove downloaded game", menu);
        Assert.DoesNotContain("Delete local save", menu);
        Press(w, InputAction.Back);
    });

    [Fact]
    public void A_download_that_fails_says_why_and_leaves_the_game_not_downloaded() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        Press(w, InputAction.Options);
        for (int i = 0; i < 10; i++) Press(w, InputAction.Down);   // six progress rows, the emulator, resume point, options, arguments, then the download
        Press(w, InputAction.Accept);

        // The test server does not exist, so the download cannot start; the message appears once the attempt has failed.
        DateTime until = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < until && !Texts(w).Contains("Couldn't download the game")) { Settle(); Thread.Sleep(50); }
        Assert.Contains("Couldn't download the game", Texts(w));

        Press(w, InputAction.Accept);                              // OK
        Assert.False(Fixture.Services.Cache.IsRomCached(Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101)));
        Assert.DoesNotContain("Couldn't download the game", Texts(w));
    });

    [Fact]
    public void A_game_that_is_not_downloaded_says_so_without_claiming_to_stream() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        List<string> texts = Texts(w);
        Assert.Contains("Not downloaded", texts);
        Assert.DoesNotContain("Streams on play", texts);
    });

    [Fact]
    public void A_long_description_can_be_read_in_full() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        Assert.False(IsShown(w, "Read the full description  \u203A"));       // Altered Beast has no description

        Press(w, InputAction.Down, InputAction.Down);               // Road Rash, which has a long one
        Assert.True(IsShown(w, "Read the full description  \u203A"));
        Shot(w, "game-long-description");

        Press(w, InputAction.Right);                                // the controller's highlight moves onto the link
        Shot(w, "game-description-link-focused");
        Press(w, InputAction.Accept);                               // and Accept opens it (not Play)
        List<string> texts = Texts(w);
        Assert.Contains("About this game", texts);
        Assert.Contains(texts, t => t.Contains("A second paragraph with more to read."));
        Press(w, InputAction.Accept);                               // Close
        Assert.DoesNotContain("About this game", Texts(w));

        Press(w, InputAction.Left);                                 // back on the list: Accept plays again
        Press(w, InputAction.Options);
        Assert.DoesNotContain("Read the full description", Texts(w).Where(t => t != "Read the full description  \u203A"));   // not an Options row
        Press(w, InputAction.Back);
    });

    [Fact]
    public void The_link_is_left_by_moving_the_list_or_by_back_and_is_not_offered_for_a_short_description() => Headless.Run(() =>
    {
        MainWindow w = OpenGenesisGames();
        Press(w, InputAction.Right);                                // Altered Beast has no description: nothing to move to
        Assert.False(IsShown(w, "Read the full description  \u203A"));

        Press(w, InputAction.Down, InputAction.Down);               // Road Rash
        Press(w, InputAction.Right);
        Press(w, InputAction.Back);                                 // Back only leaves the link; the list stays
        Assert.NotNull(w.GetVisualDescendants().OfType<GamesView>().SingleOrDefault());
        Press(w, InputAction.Right, InputAction.Down);              // Down returns to the list and moves it on to Sonic, which has no description
        Assert.False(IsShown(w, "Read the full description  ›"));
    });

    private static bool IsShown(MainWindow w, string text) =>
        w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);
}
