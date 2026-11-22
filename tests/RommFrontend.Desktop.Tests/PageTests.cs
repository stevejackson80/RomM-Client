using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests that each page renders and shows what it should.</summary>
public sealed class PageTests
{
    private static MainWindow Open(int tab = 0)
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
        MainWindow w = Open();
        Shot(w, "home");
        w.OnAction(InputAction.Down); w.OnAction(InputAction.Right); Settle();
        Shot(w, "home-selected");
        w.ShowTab(1); Settle(); Shot(w, "platforms");
        w.OnAction(InputAction.Accept); Settle(); Shot(w, "games");
        w.OnAction(InputAction.Back); w.ShowTab(2); Settle(); Shot(w, "collections");
        w.OnAction(InputAction.Accept); Settle(); Shot(w, "collection-games");
        w.ShowTab(3); Settle();
        TextBox box = ((Control)w.FindControl<ContentControl>("ViewHost")!.Content!).GetVisualDescendants().OfType<TextBox>().First();
        box.Text = "mar"; Settle(); Shot(w, "search");
        w.SetDevice(InputSource.Xbox);
        w.OnAction(InputAction.Back); Settle();
        w.OnAction(InputAction.Search); Settle();
        OnScreenKeyboard osk = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        osk.TypeText("mar"); Settle(); Shot(w, "keyboard");
        w.OnAction(InputAction.Back); Settle();
        w.OnAction(InputAction.Menu); Settle(); Shot(w, "menu");
    });

    [Fact]
    public void Home_shows_the_totals_and_the_three_rows() => Headless.Run(() =>
    {
        MainWindow w = Open();
        List<string> texts = Texts(w);

        Assert.IsType<HomeView>(CurrentPage(w));
        Assert.Contains("Continue playing", texts);
        Assert.Contains("Recommended", texts);
        Assert.Contains("Recently added", texts);
        Assert.Contains("games", texts);
        Assert.Contains("Desert Strike", texts);
        Assert.Contains("Because of Sonic the Hedgehog 2", texts);
    });

    [Fact]
    public void The_shoulder_buttons_walk_through_every_page() => Headless.Run(() =>
    {
        MainWindow w = Open();
        List<Type> seen = new();
        for (int i = 0; i < 8; i++)
        {
            seen.Add(CurrentPage(w).GetType());
            w.OnAction(InputAction.PageRight);
            Settle();
        }
        Assert.Equal([typeof(HomeView), typeof(PlatformsView), typeof(CollectionsView), typeof(GamesView), typeof(ActionsPage), typeof(ActionsPage), typeof(ActionsPage), typeof(ActionsPage)], seen);
        Assert.IsType<HomeView>(CurrentPage(w));   // and round again
    });

    [Fact]
    public void Platforms_lists_every_platform_and_opens_its_games() => Headless.Run(() =>
    {
        MainWindow w = Open(1);
        List<string> texts = Texts(w);
        Assert.Contains("Sega Genesis", texts);
        Assert.Contains("Super Nintendo", texts);

        foreach (int _ in new[] { 1, 2 }) { w.OnAction(InputAction.Right); Settle(); }   // Sega Genesis comes after Nintendo's two
        w.OnAction(InputAction.Accept);
        Settle();
        GamesView games = Assert.IsType<GamesView>(CurrentPage(w));
        Assert.Contains("Altered Beast", Texts(games));
        Assert.DoesNotContain("Chrono Trigger", Texts(games));   // a different platform

        w.OnAction(InputAction.Back);
        Settle();
        Assert.IsType<PlatformsView>(CurrentPage(w));
    });

    [Fact]
    public void Collections_shows_sections_and_opens_a_collection_with_its_games() => Headless.Run(() =>
    {
        MainWindow w = Open(2);
        List<string> texts = Texts(w);
        Assert.Contains("My collections", texts);
        Assert.Contains("Genres", texts);
        Assert.Contains("Franchises", texts);

        w.OnAction(InputAction.Accept);   // Favourites
        Settle();
        GamesView games = Assert.IsType<GamesView>(CurrentPage(w));
        List<string> shown = Texts(games);
        Assert.Contains("Chrono Trigger", shown);
        Assert.Contains("Desert Strike", shown);
        Assert.DoesNotContain("Altered Beast", shown);
    });

    [Fact]
    public void Search_lists_every_game_and_filters_as_you_type() => Headless.Run(() =>
    {
        MainWindow w = Open(3);
        GamesView page = Assert.IsType<GamesView>(CurrentPage(w));
        ListBox list = page.GetVisualDescendants().OfType<ListBox>().First(l => l.ItemCount == 10);
        Assert.Equal(10, list.ItemCount);

        TextBox box = page.GetVisualDescendants().OfType<TextBox>().First();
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
        MainWindow w = Open(1);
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
    public void There_is_no_menu_button_and_back_from_a_page_returns_home() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.OnAction(InputAction.Menu);                       // nothing opens: the menu is gone
        Settle();
        Assert.False(w.HasDialogOpen);
        Assert.IsType<HomeView>(CurrentPage(w));

        w.ShowTab(MainWindow.SettingsTab);
        Settle();
        Assert.Contains("Autoplay soundtracks", Texts(w));
        Assert.Contains("Button style", Texts(w));

        w.OnAction(InputAction.Back);
        Settle();
        Assert.IsType<HomeView>(CurrentPage(w));
    });

    [Fact]
    public void A_chosen_button_style_stays_whatever_device_is_used_and_Automatic_follows_it() => Headless.Run(() =>
    {
        MainWindow w = Open();
        AppSettings settings = Fixture.Services.Settings;
        try
        {
            w.ShowTab(MainWindow.SettingsTab);
            Settle();
            Assert.Contains("Automatic", Texts(w));                                    // the row says Automatic, not a pad
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Down); Settle();                                    // Button style
            w.OnAction(InputAction.Accept); Settle();
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Down); Settle();                                    // Automatic, Xbox, PlayStation, then Nintendo
            w.OnAction(InputAction.Accept); Settle();
            Assert.Equal("Nintendo", settings.ButtonStyle);
            Assert.Contains("Nintendo", Texts(w));                                     // just the style, no pad name

            w.SetDevice(InputSource.Xbox);
            Assert.Equal(InputSource.Nintendo, w.GlyphDevice);                         // another pad does not change it
            w.SetDevice(InputSource.KeyboardMouse);
            Assert.Equal(InputSource.Nintendo, w.GlyphDevice);                         // nor does the keyboard or mouse
            Assert.Equal(InputSource.Nintendo, w.ActiveDevice);
            Assert.False(w.UsingController);                                           // (the pointer still follows the real device)

            settings.ButtonStyle = "";
            w.ButtonStyleChanged();
            Assert.Equal(InputSource.KeyboardMouse, w.GlyphDevice);                    // Automatic follows the device again
            w.SetDevice(InputSource.PlayStation);
            Assert.Equal(InputSource.PlayStation, w.GlyphDevice);
        }
        finally { settings.ButtonStyle = ""; w.SetDevice(InputSource.KeyboardMouse); }
    });
    [Fact]
    public void A_narrow_bar_keeps_only_the_current_pages_name_so_the_signs_are_not_hidden() => Headless.Run(() =>
    {
        MainWindow w = Open();
        TabBar bar = w.FindControl<RommFrontend.Desktop.Ui.TabBar>("Tabs")!;
        w.Width = 1400; w.Height = 900; Settle();
        Assert.True(bar.IsCompact);
        List<string> texts = Texts(w);
        Assert.Contains("Home", texts);
        Assert.DoesNotContain("Emulators", texts);   // the others are just icons (with a tooltip)

        w.Width = 1900; Settle();
        Assert.False(bar.IsCompact);
        Assert.Contains("Emulators", Texts(w));
    });
    [Fact]
    public void The_four_new_pages_hold_what_the_main_menu_did() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Dictionary<int, string[]> all = new()
        {
            [MainWindow.LibraryTab] = ["Sync library", "Accounts", "Server settings"],
            [MainWindow.EmulatorsTab] = ["Check for emulator updates", "Controller test"],
            [MainWindow.SettingsTab] = ["Fullscreen", "Autoplay soundtracks", "Discord status", "Button style"],
            [MainWindow.AboutTab] = ["Check for updates", "Quit"],
        };
        foreach ((int tab, string[]? labels) in all)
        {
            w.ShowTab(tab);
            Settle();
            List<string> texts = Texts(w);
            foreach (string label in labels) Assert.Contains(label, texts);
        }
    });
}
