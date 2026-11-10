using RommFrontend.Core.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;

namespace RommFrontend.App.Views;

public sealed class GameItem(RommRom rom, bool cached)
{
    public RommRom Rom { get; } = rom;
    public string Title => Rom.Title;
    public bool Cached { get; set; } = cached;
    public string CacheMark => Cached ? "●" : "";
}

public partial class GamesView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly RommPlatform _platform;
    private readonly List<GameItem> _all;
    private CancellationTokenSource? _coverCts;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Jump letter", Glyph.PageLeft, Glyph.PageRight),
        new("Play", Glyph.Confirm),
        new("Search", Glyph.Search),
        new("Options", Glyph.Options),
        new("Back", Glyph.Back),
    ];

    public GamesView(AppServices svc, MainWindow host, RommPlatform platform)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;
        _platform = platform;
        _all = (svc.Library.Current?.Roms ?? new())
            .Where(r => r.PlatformId == platform.Id)
            .OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .Select(r => new GameItem(r, svc.Cache.IsRomCached(r)))
            .ToList();
        Title.Text = platform.Title;
        ApplyFilter("");
    }

    /// <summary>Captions name the buttons of whatever the player is using right now.</summary>
    public void OnDeviceChanged(InputSource device)
    {
        BackButton.Content = HintBar.Caption("Back", Glyph.Back, device, icon: "←");
        PlayButton.Content = HintBar.Caption("Play", Glyph.Confirm, device, icon: "▶");
        SearchPlaceholder.Children.Clear();
        SearchPlaceholder.Children.Add(new TextBlock { Text = "Search games…", FontSize = 20, Foreground = (System.Windows.Media.Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center });
        var searchGlyph = HintBar.ButtonVisual(device, Glyph.Search);
        searchGlyph.Margin = new Thickness(12, 0, 0, 0);
        SearchPlaceholder.Children.Add(searchGlyph);
    }

    public void OnShown()
    {
        foreach (var g in _all) g.Cached = _svc.Cache.IsRomCached(g.Rom);
        var i = List.SelectedIndex;
        ApplyFilter(SearchBox.Text, keepSelection: true);
        if (i >= 0 && i < List.Items.Count) List.SelectedIndex = i;
    }

    private void ApplyFilter(string text, bool keepSelection = false)
    {
        var q = text.Trim();
        var items = q.Length == 0 ? _all : _all.Where(g => GameSearch.Rank(g.Title, q) >= 0).ToList();
        List.ItemsSource = items;
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SubTitle.Text = q.Length == 0 ? $"{_all.Count} games" : $"{items.Count} of {_all.Count} games matching “{q}”";
        if (!keepSelection) List.SelectedIndex = items.Count > 0 ? 0 : -1;
    }

    private GameItem? Selected => List.SelectedItem as GameItem;

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter(SearchBox.Text);
        UpdateDropdown();
    }

    // ---------- suggestions (dropdown while typing on a keyboard, side list in the on-screen keyboard) ----------

    private IReadOnlyList<Suggestion> Suggest(string text) =>
        GameSearch.Best(_all, g => g.Title, text, 8)
            .Select(g => new Suggestion(g.Title, g.Rom.Regions.Count > 0 ? string.Join(", ", g.Rom.Regions) : FormatSize(g.Rom.FsSizeBytes), g))
            .ToList();

    private void UpdateDropdown()
    {
        if (!SearchBox.IsKeyboardFocused || SearchBox.Text.Trim().Length == 0) { SuggestPopup.IsOpen = false; return; }
        var matches = Suggest(SearchBox.Text);
        SuggestList.ItemsSource = matches;
        SuggestList.SelectedIndex = matches.Count > 0 ? 0 : -1;
        SuggestPopup.IsOpen = matches.Count > 0;
    }

    private void OnSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdateDropdown();

    private void OnSearchLostFocus(object sender, KeyboardFocusChangedEventArgs e) => SuggestPopup.IsOpen = false;

    private void OnSuggestClick(object sender, MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(SuggestList, e.OriginalSource) is Suggestion s) PickSuggestion(s);
    }

    private void MoveSuggestion(int delta)
    {
        if (SuggestList.Items.Count == 0) return;
        SuggestList.SelectedIndex = Math.Clamp(SuggestList.SelectedIndex + delta, 0, SuggestList.Items.Count - 1);
        SuggestList.ScrollIntoView(SuggestList.SelectedItem);
    }

    /// <summary>Jump straight to a game: clear the filter so it sits in the full list, then select it.</summary>
    private void PickSuggestion(Suggestion s)
    {
        if (s.Tag is not GameItem g) return;
        SuggestPopup.IsOpen = false;
        SearchBox.Text = "";
        HideSearch(false);
        List.SelectedItem = g;
        List.ScrollIntoView(g);
    }

    private async Task EditWithKeyboardAsync()
    {
        var result = await _host.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = $"Search {_platform.Title}",
            Initial = SearchBox.Text,
            Suggest = Suggest,
            TextChanged = text => SearchBox.Text = text, // the list behind filters live as you type
        });
        if (result.Picked != null) PickSuggestion(result.Picked);
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(List, e.OriginalSource) is GameItem) _ = PlaySelectedAsync();
    }

    private async void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _coverCts?.Cancel();
        _coverCts = new CancellationTokenSource();
        var ct = _coverCts.Token;
        if (Selected is not { } g)
        {
            Cover.Source = null; DetailTitle.Text = DetailMeta.Text = DetailSummary.Text = "";
            return;
        }
        var rom = g.Rom;
        DetailTitle.Text = rom.Title;
        DetailMeta.Text = string.Join("  ·  ", new[]
        {
            FormatSize(rom.FsSizeBytes), rom.Regions.Count > 0 ? string.Join(", ", rom.Regions) : null,
            g.Cached ? "Downloaded" : "Streams on play",
        }.Where(s => !string.IsNullOrEmpty(s)));
        DetailSummary.Text = rom.Summary ?? "";
        Cover.Source = null;

        try
        {
            await Task.Delay(120, ct); // don't fetch covers while the user is scrolling quickly
            var file = await _svc.Cache.GetCoverAsync(rom, ct);
            if (file is null || ct.IsCancellationRequested) return;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 600;
            bmp.UriSource = new Uri(file);
            bmp.EndInit();
            bmp.Freeze();
            Cover.Source = bmp;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* bad/missing cover art is not worth interrupting for */ }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        <= 0 => "",
        < 1L << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB",
    };

    private async Task PlaySelectedAsync()
    {
        if (Selected is not { } g) return;
        await _host.Play.PlayAsync(g.Rom);
        g.Cached = _svc.Cache.IsRomCached(g.Rom);
        List.Items.Refresh();
    }

    private async Task ShowOptionsAsync()
    {
        if (Selected is not { } g) return;
        var options = g.Cached ? new[] { "Play", "Remove from cache", "Cancel" } : ["Play", "Cancel"];
        var pick = await _host.ChoiceAsync(g.Title, g.Cached ? "This game is stored locally." : "This game has not been downloaded.", options);
        if (pick == 0) await PlaySelectedAsync();
        else if (g.Cached && pick == 1)
        {
            _svc.Cache.RemoveRom(g.Rom);
            g.Cached = false;
            List.Items.Refresh();
            OnSelectionChanged(this, null!);
        }
    }

    private void Move(int delta)
    {
        if (List.Items.Count == 0) return;
        List.SelectedIndex = Math.Clamp(Math.Max(0, List.SelectedIndex) + delta, 0, List.Items.Count - 1);
        List.ScrollIntoView(List.SelectedItem);
    }

    private void JumpLetter(int dir)
    {
        if (List.Items.Count == 0) return;
        static char Initial(GameItem g) => g.Title.Length == 0 ? '#' : char.IsLetter(g.Title[0]) ? char.ToUpperInvariant(g.Title[0]) : '#';
        var items = (IReadOnlyList<GameItem>)List.ItemsSource;
        var i = Math.Max(0, List.SelectedIndex);
        var start = Initial(items[i]);
        if (dir > 0)
        {
            while (i < items.Count - 1 && Initial(items[i]) == start) i++;
        }
        else
        {
            while (i > 0 && Initial(items[i]) == start) i--;           // leave current letter
            var letter = Initial(items[i]);
            while (i > 0 && Initial(items[i - 1]) == letter) i--;      // go to start of previous letter
        }
        List.SelectedIndex = i;
        List.ScrollIntoView(List.SelectedItem);
    }

    private void ShowSearch() => Keyboard.Focus(SearchBox);

    /// <summary>Leaves the search box (optionally clearing it) so navigation input drives the list again.</summary>
    private void HideSearch(bool clear)
    {
        if (clear) SearchBox.Text = "";
        Keyboard.ClearFocus();
    }

    // ---------- mouse ----------

    private void OnRowDown(object sender, MouseButtonEventArgs e)
    {
        // Items aren't focusable (controller-driven), so WPF won't select them on click by itself.
        if (MouseHelpers.ItemAt(List, e.OriginalSource) is GameItem g)
        {
            HideSearch(false);
            List.SelectedItem = g;
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _host.GoBack();

    private void OnPlayClick(object sender, RoutedEventArgs e) => _ = PlaySelectedAsync();

    public bool Handle(InputAction action)
    {
        var searching = SearchBox.IsKeyboardFocused;
        switch (action)
        {
            case InputAction.Up:
                if (searching && SuggestPopup.IsOpen) { MoveSuggestion(-1); return true; }
                if (searching) HideSearch(false);
                Move(-1);
                return true;
            case InputAction.Down:
                if (searching && SuggestPopup.IsOpen) { MoveSuggestion(1); return true; }
                if (searching) HideSearch(false);
                Move(1);
                return true;
            case InputAction.PageLeft: JumpLetter(-1); return true;
            case InputAction.PageRight: JumpLetter(1); return true;
            case InputAction.Search:
                // Controller: on-screen keyboard. Keyboard/mouse: type straight into the box (with the dropdown).
                if (_host.UsingController) _ = EditWithKeyboardAsync(); else ShowSearch();
                return true;
            case InputAction.Options: _ = ShowOptionsAsync(); return true;
            case InputAction.Accept:
                if (searching)
                {
                    if (SuggestPopup.IsOpen && SuggestList.SelectedItem is Suggestion s) PickSuggestion(s); else HideSearch(false);
                }
                else _ = PlaySelectedAsync();
                return true;
            case InputAction.Back:
                if (searching || SearchBox.Text.Length > 0) HideSearch(true); else _host.GoBack();
                // (Back first clears an active search, then leaves the list.)
                return true;
            case InputAction.Menu: _ = _host.ShowMainMenuAsync(); return true;
        }
        return false;
    }
}
