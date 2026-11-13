using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;
using RommFrontend.Desktop;

namespace RommFrontend.Desktop.Tests;

public sealed class PageTests
{
    private static MainWindow Open(int tab = 0)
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

    private static Control CurrentPage(MainWindow w) => (Control)w.FindControl<ContentControl>("ViewHost")!.Content!;

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618   // the replacement overload needs encoder options that are not worth setting up for a test picture
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    /// <summary>Saves a picture of each page when ROMM_SCREENSHOT_DIR is set (for looking at the result; asserts nothing).</summary>
    [Fact]
    public void Pictures_of_every_page_can_be_taken() => Headless.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 }) return;
        var w = Open();
        Shot(w, "home");
        w.OnAction(InputAction.Down); w.OnAction(InputAction.Right); Settle();
        Shot(w, "home-selected");
        w.ShowTab(1); Settle(); Shot(w, "platforms");
        w.OnAction(InputAction.Accept); Settle(); Shot(w, "games");
        w.OnAction(InputAction.Back); w.ShowTab(2); Settle(); Shot(w, "collections");
        w.OnAction(InputAction.Accept); Settle(); Shot(w, "collection-games");
        w.ShowTab(3); Settle();
        var box = ((Control)w.FindControl<ContentControl>("ViewHost")!.Content!).GetVisualDescendants().OfType<TextBox>().First();
        box.Text = "mar"; Settle(); Shot(w, "search");
        w.SetDevice(InputSource.Xbox);
        w.OnAction(InputAction.Back); Settle();
        w.OnAction(InputAction.Search); Settle();
        var osk = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        osk.TypeText("mar"); Settle(); Shot(w, "keyboard");
        w.OnAction(InputAction.Back); Settle();
        w.OnAction(InputAction.Menu); Settle(); Shot(w, "menu");
    });

    [Fact]
    public void Home_shows_the_totals_and_the_three_rows() => Headless.Run(() =>
    {
        var w = Open();
        var texts = Texts(w);

        Assert.IsType<HomeView>(CurrentPage(w));
        Assert.Contains("Continue playing", texts);
        Assert.Contains("Recommended", texts);
        Assert.Contains("Recently added", texts);
        Assert.Contains("games", texts);
        Assert.Contains("Desert Strike", texts);
        Assert.Contains("Because of Sonic the Hedgehog 2", texts);
    });

    [Fact]
    public void The_shoulder_buttons_walk_through_the_four_pages() => Headless.Run(() =>
    {
        var w = Open();
        var seen = new List<Type>();
        for (var i = 0; i < 4; i++)
        {
            seen.Add(CurrentPage(w).GetType());
            w.OnAction(InputAction.PageRight);
            Settle();
        }
        Assert.Equal([typeof(HomeView), typeof(PlatformsView), typeof(CollectionsView), typeof(GamesView)], seen);
        Assert.IsType<HomeView>(CurrentPage(w));   // and round again
    });

    [Fact]
    public void Platforms_lists_every_platform_and_opens_its_games() => Headless.Run(() =>
    {
        var w = Open(1);
        var texts = Texts(w);
        Assert.Contains("Sega Genesis", texts);
        Assert.Contains("Super Nintendo", texts);

        foreach (var _ in new[] { 1, 2 }) { w.OnAction(InputAction.Right); Settle(); }   // Sega Genesis comes after Nintendo's two
        w.OnAction(InputAction.Accept);
        Settle();
        var games = Assert.IsType<GamesView>(CurrentPage(w));
        Assert.Contains("Altered Beast", Texts(games));
        Assert.DoesNotContain("Chrono Trigger", Texts(games));   // a different platform

        w.OnAction(InputAction.Back);
        Settle();
        Assert.IsType<PlatformsView>(CurrentPage(w));
    });

    [Fact]
    public void Collections_shows_sections_and_opens_a_collection_with_its_games() => Headless.Run(() =>
    {
        var w = Open(2);
        var texts = Texts(w);
        Assert.Contains("My collections", texts);
        Assert.Contains("Genres", texts);
        Assert.Contains("Franchises", texts);

        w.OnAction(InputAction.Accept);   // Favourites
        Settle();
        var games = Assert.IsType<GamesView>(CurrentPage(w));
        var shown = Texts(games);
        Assert.Contains("Chrono Trigger", shown);
        Assert.Contains("Desert Strike", shown);
        Assert.DoesNotContain("Altered Beast", shown);
    });

    [Fact]
    public void Search_lists_every_game_and_filters_as_you_type() => Headless.Run(() =>
    {
        var w = Open(3);
        var page = Assert.IsType<GamesView>(CurrentPage(w));
        var list = page.GetVisualDescendants().OfType<ListBox>().First(l => l.ItemCount == 10);
        Assert.Equal(10, list.ItemCount);

        var box = page.GetVisualDescendants().OfType<TextBox>().First();
        box.Text = "mario";
        Settle();
        Assert.Equal(1, list.ItemCount);

        box.Text = "";
        Settle();
        Assert.Equal(10, list.ItemCount);
    });

    [Fact]
    public void Up_from_the_top_of_a_page_focuses_the_bar_and_down_returns() => Headless.Run(() =>
    {
        var w = Open(1);
        w.OnAction(InputAction.Up);
        Settle();
        w.OnAction(InputAction.Right);   // changes page while the bar has the focus
        Settle();
        Assert.IsType<CollectionsView>(CurrentPage(w));
        w.OnAction(InputAction.Down);
        Settle();
        Assert.IsType<CollectionsView>(CurrentPage(w));
    });

    [Fact]
    public void The_menu_opens_over_the_page_and_closes_with_back() => Headless.Run(() =>
    {
        var w = Open();
        w.OnAction(InputAction.Menu);
        Settle();
        Assert.True(w.HasDialogOpen);
        Assert.Contains("Sync library", Texts(w));

        w.OnAction(InputAction.Back);
        Settle();
        Assert.False(w.HasDialogOpen);
    });
}
