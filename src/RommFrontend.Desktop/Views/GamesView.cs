using RommFrontend.Desktop.Services;
using RommFrontend.Core.Emulators;
using System.ComponentModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;
using RommFrontend.Core.Updates;
using RommFrontend.Core.Saves;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// A list of games with a search box and a detail panel: one platform's games, a collection's games, or the whole library
/// (the Search page). The detail panel shows the cover, your progress on the server, and the play button.
/// </summary>
public sealed partial class GamesView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly GameListSource _source;
    private readonly List<GameItem> _all;
    private readonly Color _accent;
    private readonly SemaphoreSlim _thumbGate = new(3);   // don't open dozens of cover downloads at once
    private CancellationTokenSource? _coverCts;
    private GameItem? _shown;

    private readonly Border _backdrop = new() { IsHitTestVisible = false };
    private readonly Border _logoBacking = new() { Width = 76, Height = 76, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 20, 0) };
    private readonly TextBlock _platformInitial = new() { FontSize = 36, FontWeight = FontWeight.Bold, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg };
    private readonly Image _platformIcon = new() { Stretch = Stretch.Uniform, Margin = new Thickness(8) };
    private readonly TextBlock _title = new() { FontSize = 42, FontWeight = FontWeight.Bold, Foreground = Palette.Fg };
    private readonly WrapPanel _chips = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _backButton = new() { Content = "←  Back", VerticalAlignment = VerticalAlignment.Top, Focusable = false };
    private readonly TextBox _searchBox = new() { PlaceholderText = "Search games…" };
    private readonly ListBox _list = new() { Classes = { "plain" }, SelectionMode = SelectionMode.Single };
    private readonly TextBlock _emptyText = new() { FontSize = 22, Margin = new Thickness(12, 6, 0, 0), Foreground = Palette.Muted, IsVisible = false };
    private readonly ListBox _suggestList = new() { Classes = { "plain" }, MaxHeight = 340 };
    private readonly Border _suggestPanel;
    private readonly Border _hero = new() { CornerRadius = new CornerRadius(24), Margin = new Thickness(0, 0, 0, 8), ClipToBounds = true };
    private readonly Image _cover = new() { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 400 };
    private readonly TextBlock _detailTitle = new() { FontSize = 28, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, MaxHeight = 76, Foreground = Palette.Fg };
    private readonly WrapPanel _detailChips = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _detailSummary = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, MaxHeight = 160, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Muted, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _readMore = new() { Text = "Read the full description  \u203A", FontSize = 14, Foreground = Palette.Accent, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _readMoreBox = new() { Padding = new Thickness(10, 4), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left, IsVisible = false, Background = Brushes.Transparent };
    private bool _onReadMore;   // the controller's highlight is on the link (Right from the list; Left or Back returns)
    /// <summary>A description longer than this (in characters) does not fit the panel, so it offers to be read in full.</summary>
    private const int LongDescription = 300;
    private readonly StackPanel _statsRows = new();
    private readonly Border _statsCard = new() { Background = Palette.Dark, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8), Margin = new Thickness(0, 0, 0, 14), IsVisible = false };
    private readonly Border _soundCard = new() { Background = Palette.Dark, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 12), Margin = new Thickness(0, 0, 0, 14), IsVisible = false };
    private readonly ContentControl _soundIcon = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
    private readonly TextBlock _soundTitle = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Fg };
    private readonly TextBlock _soundInfo = new() { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Muted };
    private readonly ProgressBar _soundProgress = new() { Height = 4, Margin = new Thickness(0, 8, 0, 0), Minimum = 0, Maximum = 1, Background = Palette.Hex("#33FFFFFF"), BorderThickness = new Thickness(0), IsVisible = false };
    private readonly Button _soundButton = new() { Focusable = false, Padding = new Thickness(16, 6), FontSize = 17, Margin = new Thickness(14, 0, 0, 0), Foreground = Palette.Fg };
    private readonly Button _playButton = new() { HorizontalContentAlignment = HorizontalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Focusable = false, Padding = new Thickness(0, 12) };

    public IReadOnlyList<Hint> Hints { get; }

    private bool IsTopLevel => _source.IsSearchPage;

    public GamesView(AppServices svc, MainWindow host, RommPlatform platform)
        : this(svc, host, GameListSource.ForPlatform(svc.Library.Current, platform)) { }

    public GamesView(AppServices svc, MainWindow host, GameListSource source)
    {
        _svc = svc;
        _host = host;
        _source = source;
        _accent = Palette.ParseAccent(source.AccentHex);
        IBrush accentBrush = Palette.Brush(_accent);
        Focusable = true;

        Hints =
        [
            new("Move", Glyph.Move),
            source.IsSearchPage ? new("Page", Glyph.PageLeft, Glyph.PageRight) : new("Jump letter", Glyph.PageLeft, Glyph.PageRight),
            new("Play", Glyph.Confirm),
            new("Search", Glyph.Search),
            new("Options", Glyph.Options),
            new(source.IsSearchPage ? "Home" : "Back", Glyph.Back),
        ];

        // A list that mixes platforms names each game's platform and tints it with that platform's colour.
        Dictionary<int, RommPlatform> platforms = (svc.Library.Current?.Platforms ?? new()).ToDictionary(p => p.Id);
        Dictionary<int, IBrush> brushes = new();
        GameItem Make(RommRom r)
        {
            if (!source.MixedPlatforms || !platforms.TryGetValue(r.PlatformId, out RommPlatform? p))
                return new GameItem(r, svc.Cache.IsRomCached(r), accentBrush);
            if (!brushes.TryGetValue(p.Id, out IBrush? b)) brushes[p.Id] = b = Palette.Brush(Palette.ParseAccent(PlatformStyle.AccentHex(p.Slug, p.FamilyName)));
            return new GameItem(r, svc.Cache.IsRomCached(r), b, p.Title);
        }

        _all = source.Roms.OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase).Select(Make).ToList();
        foreach (GameItem g in _all) g.Played = PlayedText(g.Rom);

        _suggestPanel = new Border
        {
            Background = Palette.Panel, BorderBrush = Palette.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(4), Margin = new Thickness(0, 4, 0, 0), VerticalAlignment = VerticalAlignment.Top, IsVisible = false,
            Child = _suggestList,
        };

        BuildLayout();
        WireEvents();

        _title.Text = source.Title;
        if (source.Icon != null) _logoBacking.Child = Icons.Make(source.Icon, 38, Brushes.White, 2.2);
        else
        {
            _platformInitial.Text = source.Title.Length > 0 ? source.Title[..1].ToUpperInvariant() : "?";
            _logoBacking.Child = new Grid { Children = { _platformInitial, _platformIcon } };
        }
        if (IsTopLevel) _backButton.IsVisible = false;
        StyleForSource();
        UpdateChips();
        ApplyFilter("");
        if (source.SelectRomId is { } want && _all.FirstOrDefault(g => g.Rom.Id == want) is { } pick)
        {
            _list.SelectedItem = pick;
            _list.AttachedToVisualTree += (_, _) => _list.ScrollIntoView(pick);
        }
        _ = LoadPlatformIconAsync();

        svc.StatsChanged += OnStatsChanged;
        host.Soundtrack.Changed += OnSoundtrackChanged;
        _soundButton.Click += (_, _) => { if (Selected is { HasSoundtrack: true } g) _ = ToggleSoundtrackAsync(g); };
        DetachedFromVisualTree += (_, _) =>
        {
            svc.StatsChanged -= OnStatsChanged;
            host.Soundtrack.Changed -= OnSoundtrackChanged;
            _autoplayCts?.Cancel();
            if (host.Soundtrack.IsActive) host.Soundtrack.Stop();   // no game is selected any more
        };
    }

    // ------------------------------------------------------------------ layout

    private void BuildLayout()
    {
        DockPanel header = new() { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(_backButton, Dock.Right);
        header.Children.Add(_backButton);
        header.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { _logoBacking, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _chips } } },
        });

        _list.ItemTemplate = new FuncDataTemplate<GameItem>((g, _) => g is null ? new Border() : BuildRow(g), supportsRecycling: false);
        _suggestList.ItemTemplate = new FuncDataTemplate<Suggestion>((s, _) =>
        {
            DockPanel row = new() { Margin = new Thickness(10, 6) };
            TextBlock detail = new() { Text = s?.Detail ?? "", FontSize = 15, Margin = new Thickness(14, 0, 0, 0), Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(detail, Dock.Right);
            row.Children.Add(detail);
            row.Children.Add(new TextBlock { Text = s?.Title ?? "", FontSize = 20, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Fg });
            return row;
        }, supportsRecycling: false);
        _suggestList.SelectionChanged += (_, _) => { };

        _hero.Child = BuildDetail();

        // One grid: the header spans the page; the search box and list are on the left, the detail panel on the right.
        Grid listArea = new() { Children = { _list, _emptyText, _suggestPanel } };
        Grid columns = new()
        {
            ColumnDefinitions = new ColumnDefinitions("*,28,560"), RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            Margin = new Thickness(48, 8, 48, 12),
        };
        columns.Children.Add(header);
        Grid.SetColumnSpan(header, 3);
        _searchBox.Margin = new Thickness(0, 0, 0, 12);
        Grid.SetRow(_searchBox, 1);
        columns.Children.Add(_searchBox);
        Grid.SetRow(listArea, 2);
        columns.Children.Add(listArea);
        Grid.SetRow(_hero, 1);
        Grid.SetRowSpan(_hero, 2);
        Grid.SetColumn(_hero, 2);
        columns.Children.Add(_hero);

        Content = new Grid { Children = { _backdrop, columns } };
    }

    private Control BuildDetail()
    {
        Border coverFrame = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, CornerRadius = new CornerRadius(12),
            ClipToBounds = true, Margin = new Thickness(0, 0, 0, 14), Child = _cover,
            BoxShadow = BoxShadows.Parse("0 8 28 0 #8C000000"),
        };
        _statsCard.Child = _statsRows;
        StackPanel soundText = new() { VerticalAlignment = VerticalAlignment.Center, Children = { _soundTitle, _soundInfo, _soundProgress } };
        Grid soundRow = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        soundRow.Children.Add(_soundIcon);
        Grid.SetColumn(soundText, 1);
        soundRow.Children.Add(soundText);
        Grid.SetColumn(_soundButton, 2);
        soundRow.Children.Add(_soundButton);
        _soundCard.Child = soundRow;

        _detailSummary.PointerReleased += (_, _) => { if (Selected is { } open && IsLong(open.Rom)) _ = ShowDescriptionAsync(open.Rom); };
        _readMoreBox.Child = _readMore;
        _readMoreBox.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        _readMoreBox.PointerReleased += (_, _) => { if (Selected is { } open) _ = ShowDescriptionAsync(open.Rom); };
        StackPanel info = new() { Children = { _detailTitle, _detailChips, _detailSummary, _readMoreBox, _statsCard, _soundCard, _playButton } };
        Grid grid = new() { Margin = new Thickness(28, 24, 28, 22), RowDefinitions = new RowDefinitions("*,Auto") };
        grid.Children.Add(coverFrame);
        Grid.SetRow(info, 1);
        grid.Children.Add(info);
        return grid;
    }

    private Control BuildRow(GameItem g)
    {
        Border ring = new()
        {
            CornerRadius = new CornerRadius(14), BorderBrush = g.AccentBrush, BorderThickness = new Thickness(2.5), Opacity = 0,
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(100) }],
        };
        Border wash = new()
        {
            CornerRadius = new CornerRadius(14), Background = g.AccentBrush, Opacity = 0, IsHitTestVisible = false,
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }],
        };

        TextBlock initial = new() { Text = g.Initial, FontSize = 26, FontWeight = FontWeight.Bold, Opacity = 0.3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg };
        Image thumb = new() { Stretch = Stretch.UniformToFill, Source = g.Thumb };
        Border thumbBox = new()
        {
            Width = 56, Height = 72, CornerRadius = new CornerRadius(8), Background = Palette.Hex("#33000000"), ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center, Child = new Grid { Children = { initial, thumb } },
        };

        TextBlock meta = new() { Text = g.Meta, FontSize = 14, Margin = new Thickness(0, 3, 0, 0), Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis };
        StackPanel text = new()
        {
            Margin = new Thickness(16, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Text = g.Title, FontSize = 21, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Fg }, meta },
        };

        Control soundtrack = Icons.Make("music", 20, g.AccentBrush, 1.8);
        soundtrack.Margin = new Thickness(0, 0, 12, 0);
        soundtrack.IsVisible = g.HasSoundtrack;
        Control downloaded = Icons.Make("check", 20, Palette.Fg, 2.2);
        downloaded.IsVisible = g.Cached;
        StackPanel badges = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { soundtrack, downloaded } };

        Grid content = new() { Margin = new Thickness(12, 0, 18, 0), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        content.Children.Add(thumbBox);
        Grid.SetColumn(text, 1);
        content.Children.Add(text);
        Grid.SetColumn(badges, 2);
        content.Children.Add(badges);

        Border card = new()
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(14), RenderTransformOrigin = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            Child = new Grid { Children = { wash, ring, content } },
        };
        // The selected card grows a little to the right; the right margin leaves room so the ring isn't cut off by the list's edge.
        Grid row = new() { Height = 88, Margin = new Thickness(0, 3, 26, 3), Children = { card }, Tag = g };

        void ApplyGrowth() => card.RenderTransform = g.Selected ? new ScaleTransform(SelectedGrowth(card.Bounds.Width), 1.03) : null;
        card.SizeChanged += (_, _) => ApplyGrowth();   // the growth is a fixed number of pixels, so it follows the window width

        void Sync()
        {
            ring.Opacity = g.Selected ? 1 : 0;
            wash.Opacity = g.Selected ? 0.2 : 0;
            ApplyGrowth();
            thumb.Source = g.Thumb;
            meta.Text = g.Meta;
            downloaded.IsVisible = g.Cached;
        }
        void OnChanged(object? s, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(Sync);
        row.AttachedToVisualTree += (_, _) =>
        {
            g.PropertyChanged += OnChanged;
            Sync();
            if (g.Thumb is null) _ = LoadThumbAsync(g);
        };
        row.DetachedFromVisualTree += (_, _) => g.PropertyChanged -= OnChanged;
        return row;
    }

    private void WireEvents()
    {
        _backButton.Click += (_, _) => _host.GoBack();
        _playButton.Click += (_, _) => _ = PlaySelectedAsync();
        _list.SelectionChanged += OnSelectionChanged;
        _list.AddHandler(PointerPressedEvent, OnRowPressed, RoutingStrategies.Tunnel);
        _list.DoubleTapped += (_, e) =>
        {
            if (FindRow(e.Source) is not null) _ = PlaySelectedAsync();
        };
        _searchBox.TextChanged += (_, _) =>
        {
            // The event can arrive after the text was already applied (picking a suggestion clears the box and selects a game).
            if ((_searchBox.Text ?? "") != _appliedFilter) ApplyFilter(_searchBox.Text ?? "");
            UpdateDropdown();
        };
        _searchBox.GotFocus += (_, _) => UpdateDropdown();
        _searchBox.LostFocus += (_, _) => _suggestPanel.IsVisible = false;
        _suggestList.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_suggestList.SelectedItem is Suggestion s && SuggestionUnder(e.Source) is { } hit) PickSuggestion(hit);
        }, RoutingStrategies.Tunnel);
    }

    // ------------------------------------------------------------------ look

    private void StyleForSource()
    {
        _backdrop.Background = Palette.Glow(_accent);
        _hero.Background = Palette.HeroFill(_accent);
        _playButton.Background = Palette.Brush(_accent);
        _playButton.Foreground = Palette.TextOn(_accent);
        _logoBacking.Background = Palette.Brush(Palette.WithAlpha(_accent, 0xD0));   // keeps dark logos readable
        _backButton.Foreground = Palette.Fg;
    }

    private async Task LoadPlatformIconAsync()
    {
        if (_source.Platform is not { } platform) return;
        try
        {
            string? file = await _svc.Cache.GetPlatformIconAsync(platform);
            if (file != null && Images.LoadFull(file) is { } bmp) _platformIcon.Source = bmp;
        }
        catch (Exception) { /* the letter placeholder stays */ }
    }

    private void UpdateChips()
    {
        _chips.Children.Clear();
        _chips.Children.Add(Palette.Chip(_all.Count == 1 ? "1 game" : $"{_all.Count} games", 15));
        int downloaded = _all.Count(g => g.Cached);
        if (downloaded > 0) _chips.Children.Add(Palette.Chip($"{downloaded} downloaded", 15, Palette.Brush(_accent)));
        int sound = _all.Count(g => g.HasSoundtrack);
        if (sound > 0) _chips.Children.Add(Palette.Chip($"♪ {sound} with soundtrack", 15));
    }

    public void OnDeviceChanged(InputSource device)
    {
        _backButton.Content = HintBar.Caption("Back", Glyph.Back, device, icon: "←");
        _playButton.Content = HintBar.Caption("Play", Glyph.Confirm, device, icon: "▶", fontSize: 24, foreground: Palette.TextOn(_accent));
        _searchBox.PlaceholderText = "Search games…";
        UpdateSoundCard();
    }

    /// <summary>
    /// How much wider the selected game's card is drawn. A fixed 14 pixels to the right however wide the window is (a percentage
    /// grew past the room left for it on wide screens and the highlight was cut off by the list's edge).
    /// </summary>
    internal static double SelectedGrowth(double cardWidth) => 1 + 14.0 / Math.Max(cardWidth, 200);

    public void OnShown()
    {
        foreach (GameItem g in _all) g.Cached = _svc.Cache.IsRomCached(g.Rom);
        UpdateChips();
        int i = _list.SelectedIndex;
        ApplyFilter(_searchBox.Text ?? "", keepSelection: true);
        if (i >= 0 && i < _list.ItemCount) _list.SelectedIndex = i;
        // The list was just refilled, which puts it back at the top: once it has been laid out, bring the selection into view again.
        Dispatcher.UIThread.Post(() => { if (_list.SelectedItem is { } s) _list.ScrollIntoView(s); }, DispatcherPriority.Loaded);
        // On the Search page a keyboard user should be able to just start typing.
        if (IsTopLevel && !_host.UsingController && !_searchBox.IsFocused)
            Dispatcher.UIThread.Post(() => _searchBox.Focus(), DispatcherPriority.Input);
    }

    // ------------------------------------------------------------------ list & filtering

    private string _appliedFilter = "";

    private void ApplyFilter(string text, bool keepSelection = false)
    {
        _appliedFilter = text;
        string q = text.Trim();
        List<GameItem> items = q.Length == 0 ? _all : _all.Where(g => GameSearch.Rank(g.Title, q) >= 0).ToList();
        _list.ItemsSource = items;
        _emptyText.IsVisible = items.Count == 0;
        _emptyText.Text = q.Length == 0 ? "No games." : $"No games match “{q}”.";
        if (!keepSelection) _list.SelectedIndex = items.Count > 0 ? 0 : -1;
    }

    private GameItem? Selected => _list.SelectedItem as GameItem;

    private async Task LoadThumbAsync(GameItem g)
    {
        await _thumbGate.WaitAsync();
        try
        {
            string? file = await _svc.Cache.GetCoverAsync(g.Rom);
            if (file != null && Images.Load(file, 120) is { } bmp) g.Thumb = bmp;
        }
        catch (Exception) { /* no cover: the initial placeholder stays */ }
        finally { _thumbGate.Release(); }
    }

    private static GameItem? FindRow(object? source)
    {
        for (Visual? v = source as Visual; v != null; v = v.GetVisualParent())
            if (v is Grid { Tag: GameItem g }) return g;
        return null;
    }

    private void OnRowPressed(object? sender, PointerPressedEventArgs e)
    {
        // Rows aren't focusable (controller-driven), so a click doesn't select them by itself.
        if (FindRow(e.Source) is { } g)
        {
            HideSearch(false);
            _list.SelectedItem = g;
        }
    }

    // ------------------------------------------------------------------ search & suggestions

    private IReadOnlyList<Suggestion> Suggest(string text) =>
        GameSearch.Best(_all, g => g.Title, text, 8)
            .Select(g => new Suggestion(g.Title, g.Rom.Regions.Count > 0 ? string.Join(", ", g.Rom.Regions) : Format.Bytes(RomFiles.GameSizeBytes(g.Rom)), g))
            .ToList();

    private void UpdateDropdown()
    {
        if (!_searchBox.IsFocused || (_searchBox.Text ?? "").Trim().Length == 0) { _suggestPanel.IsVisible = false; return; }
        IReadOnlyList<Suggestion> matches = Suggest(_searchBox.Text ?? "");
        _suggestList.ItemsSource = matches;
        _suggestList.SelectedIndex = matches.Count > 0 ? 0 : -1;
        _suggestPanel.IsVisible = matches.Count > 0;
    }

    private Suggestion? SuggestionUnder(object? source)
    {
        for (Visual? v = source as Visual; v != null; v = v.GetVisualParent())
            if (v is ListBoxItem { DataContext: Suggestion s }) return s;
        return null;
    }

    private void MoveSuggestion(int delta)
    {
        if (_suggestList.ItemCount == 0) return;
        _suggestList.SelectedIndex = Math.Clamp(_suggestList.SelectedIndex + delta, 0, _suggestList.ItemCount - 1);
        _suggestList.ScrollIntoView(_suggestList.SelectedItem!);
    }

    /// <summary>Jump straight to a game: clear the filter so it sits in the full list, then select it.</summary>
    private void PickSuggestion(Suggestion s)
    {
        _suggestPanel.IsVisible = false;
        _searchBox.Text = "";
        ApplyFilter("");   // now, so the full list is there to select from
        HideSearch(false);
        if (s.Tag is not GameItem item) return;
        _list.SelectedItem = item;
        _list.ScrollIntoView(item);
    }

    private async Task EditWithKeyboardAsync()
    {
        KeyboardResult result = await _host.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = _source.IsSearchPage ? "Search all games" : $"Search {_source.Title}",
            Initial = _searchBox.Text ?? "",
            Suggest = Suggest,
            TextChanged = text => _searchBox.Text = text,   // the list behind filters live as you type
        });
        if (result.Picked != null) PickSuggestion(result.Picked);
        ApplyAutoplay();   // autoplay waits while the keyboard is open; pick it up again now
    }

    private bool IsSearching => _searchBox.IsFocused;

    private void ShowSearch() => _searchBox.Focus();

    /// <summary>Leaves the search box (optionally clearing it) so navigation input drives the list again.</summary>
    private void HideSearch(bool clear)
    {
        if (clear) _searchBox.Text = "";
        Focus();   // this view is focusable, so it can safely take over from the search box
    }

    // ------------------------------------------------------------------ detail panel

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        foreach (GameItem removed in e.RemovedItems.OfType<GameItem>()) removed.Selected = false;
        foreach (GameItem added in e.AddedItems.OfType<GameItem>()) added.Selected = true;

        _coverCts?.Cancel();
        _coverCts = new CancellationTokenSource();
        CancellationToken ct = _coverCts.Token;

        if (Selected is not { } g)
        {
            _shown = null;
            _cover.Source = null;
            _detailTitle.Text = _detailSummary.Text = "";
            _readMoreBox.IsVisible = false;
            SetReadMoreFocus(false);
            _detailChips.Children.Clear();
            _statsCard.IsVisible = false;
            _soundCard.IsVisible = false;
            ApplyAutoplay();   // nothing selected: the music stops
            return;
        }

        _shown = g;
        RommRom rom = g.Rom;
        _detailTitle.Text = rom.Title;
        _detailSummary.Text = rom.Summary ?? "";
        _readMoreBox.IsVisible = IsLong(rom);
        SetReadMoreFocus(false);   // a new game: the highlight is back on the list
        UpdateDetailChips(g);
        ApplyAutoplay();   // stop the previous game's music now; start this one's once the selection settles
        UpdateSoundCard();
        _cover.Source = null;

        try
        {
            await Task.Delay(120, ct);   // don't fetch covers while the player is scrolling quickly
            string? file = await _svc.Cache.GetCoverAsync(rom, ct);
            if (file is null || ct.IsCancellationRequested) return;
            if (Images.Load(file, 700) is { } bmp) _cover.Source = bmp;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* bad/missing cover art is not worth interrupting for */ }
    }

    private void UpdateDetailChips(GameItem g)
    {
        _detailChips.Children.Clear();
        foreach (string region in g.Rom.Regions) _detailChips.Children.Add(Palette.Chip(region));
        if (Format.Bytes(RomFiles.GameSizeBytes(g.Rom)) is { Length: > 0 } size) _detailChips.Children.Add(Palette.Chip(size));
        if (g.Rom.AlternateVersions.Count > 0) _detailChips.Children.Add(Palette.Chip($"{g.Rom.AlternateVersions.Count + 1} versions"));
        _detailChips.Children.Add(g.Cached
            ? Palette.Chip("✓ Downloaded", 14, Palette.Brush(_accent))
            : Palette.Chip("Not downloaded"));
        UpdateStatsPanel(g);
    }

    // ------------------------------------------------------------------ server stats

    private long PlaytimeMs(RommRom rom) => _svc.Stats.TotalMs(_svc.Library.Current, rom.Id);

    /// <summary>Row text: total time played and your status on the server.</summary>
    private string PlayedText(RommRom rom)
    {
        List<string> parts = new();
        if (PlaytimeMs(rom) is > 0 and long ms) parts.Add(StatsFormat.Duration(ms) + " played");
        if (rom.RomUser?.Status is { Length: > 0 } st) parts.Add(RomStatus.Display(st));
        if (rom.RomUser is { Backlogged: true }) parts.Add("Backlog");
        return string.Join("  ·  ", parts);
    }

    private void OnStatsChanged() => Dispatcher.UIThread.Post(() =>
    {
        foreach (GameItem g in _all) g.Played = PlayedText(g.Rom);
        if (Selected is { } sel) UpdateStatsPanel(sel);
    });

    /// <summary>The "Your progress" card under the cover: playtime, last played, status, completion and rating.</summary>
    private void UpdateStatsPanel(GameItem g)
    {
        RommRom rom = g.Rom;
        RommRomUser? user = rom.RomUser;
        _statsRows.Children.Clear();
        void Row(string label, string value, bool accent = false)
        {
            Grid grid = new() { Margin = new Thickness(0, 3, 0, 3), ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(new TextBlock { Text = label, FontSize = 15, Foreground = Palette.Muted });
            TextBlock v = new() { Text = value, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = accent ? Palette.Brush(_accent) : Palette.Fg };
            Grid.SetColumn(v, 1);
            grid.Children.Add(v);
            _statsRows.Children.Add(grid);
        }

        long ms = PlaytimeMs(rom);
        Row("Time played", StatsFormat.Duration(ms), accent: ms > 0);
        Row("Last played", StatsFormat.Ago(user?.LastPlayed, DateTimeOffset.Now));
        Row("Status", RomStatus.Display(user?.Status), accent: user?.Status is RomStatus.Finished or RomStatus.Completed100);
        if (user is { Completion: > 0 })
        {
            Row("Completion", $"{user.Completion}%");
            _statsRows.Children.Add(new ProgressBar
            {
                Minimum = 0, Maximum = 100, Value = user.Completion, Height = 6, Margin = new Thickness(0, 2, 0, 4),
                Foreground = Palette.Brush(_accent), Background = Palette.PanelHi, BorderThickness = new Thickness(0),
            });
        }
        Row("Rating", StatsFormat.Rating(user?.Rating ?? 0));
        if (user is { Difficulty: > 0 }) Row("Difficulty", $"{user.Difficulty}/10");
        if (user is { Backlogged: true }) Row("Backlog", "Yes");
        _statsCard.IsVisible = true;
    }

    /// <summary>Lights the link up as the highlighted button (the list's highlight is on the game; Right moves it here).</summary>
    private void SetReadMoreFocus(bool on)
    {
        _onReadMore = on;
        _readMoreBox.Background = on ? Palette.Accent : Brushes.Transparent;
        _readMore.Foreground = on ? Brushes.Black : Palette.Accent;
    }

    private static bool IsLong(RommRom rom) => (rom.Summary?.Length ?? 0) > LongDescription;

    /// <summary>The whole description in a scrollable box (it does not fit in the detail panel).</summary>
    private async Task ShowDescriptionAsync(RommRom rom)
    {
        List<NoteBlock> paragraphs = (rom.Summary ?? "").Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => new RommFrontend.Core.Updates.NoteBlock(RommFrontend.Core.Updates.NoteKind.Paragraph, t)).ToList();
        await _host.ShowNotesChoiceAsync(rom.Title, "About this game", paragraphs, ["Close"]);
    }

    /// <summary>Downloads the game to this computer now (what pressing play would do first), with progress and a way to cancel.</summary>
    private async Task DownloadGameAsync(GameItem g)
    {
        using (ProgressDialog progress = _host.BeginProgress($"Downloading {g.Title}"))
        {
            string romPath;
            try { romPath = await _svc.Cache.EnsureRomAsync(g.Rom, progress, progress.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                progress.Dispose();
                await _host.ShowProblemAsync("Couldn't download the game", ex.Message, ProblemInfo.For(_svc, g.Rom));
                return;
            }
            g.Cached = true;   // the tick beside it in the list
            UpdateChips();

            // Extra content kept with the game (PSP downloadable content so far) comes with it, when the emulator can use it.
            if (_svc.Emulators.GetRequirement(g.Rom.PlatformSlug ?? "", g.Rom.Id) is not { Installed: true } req) return;
            string? dlcProblems = null;
            try { dlcProblems = (await _svc.Emulators.EnsureDlcAsync(req, g.Rom, romPath, _svc.Cache, progress, progress.Token))?.ProblemText(); }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                progress.Dispose();
                await _host.ShowProblemAsync("The game downloaded, but its extra content didn't", ex.Message + "\n\nIt is tried again the next time the game starts.", ProblemInfo.For(_svc, g.Rom));
                return;
            }
            if (dlcProblems is null) return;
            progress.Dispose();
            await _host.ShowProblemAsync("Some extra content was not installed", dlcProblems, ProblemInfo.For(_svc, g.Rom));
        }
    }

    /// <summary>Edit status, completion, rating, difficulty and flags; each change is saved to the server straight away.</summary>
    private async Task EditProgressAsync(GameItem g)
    {
        RommRom rom = g.Rom;
        while (true)
        {
            RommRomUser u = rom.RomUser ?? new RommRomUser { Id = -1 };
            List<MenuEntry> entries = new()
            {
                new("status", "Status", RomStatus.Display(u.Status)),
                new("progress", "Completion", $"{u.Completion}%"),
                new("status", "Rating", StatsFormat.Rating(u.Rating)),
                new("status", "Difficulty", u.Difficulty > 0 ? $"{u.Difficulty}/10" : "Not set"),
                new("flag", "Backlog", u.Backlogged ? "On" : "Off"),
                new("play", "Now playing", u.NowPlaying ? "On" : "Off"),
            };
            // Settings that stay on this computer, below the progress that is saved to the server.
            EmulatorDefinition? emulator = ResumeMenu.EmulatorFor(_svc, rom.PlatformSlug, rom.Id);   // this game's own choice, else its platform's
            ResumeStatus resume = ResumePolicy.Resolve(_svc.Settings, emulator, _svc.Emulators.Host, rom.PlatformSlug ?? "", rom.Id);
            int emulatorRow = -1;
            IReadOnlyList<EmulatorChoiceInfo> emulatorChoices = EmulatorCatalog.ChoicesFor(rom.PlatformSlug ?? "", _svc.Emulators.Host);
            if (emulatorChoices.Count > 0)
            {
                string slugNow = rom.PlatformSlug ?? "";
                EmulatorChoiceInfo current = EmulatorCatalog.Resolve(slugNow, _svc.Settings.EmulatorForGame(rom.Id), _svc.Settings.EmulatorForPlatform(slugNow), _svc.Emulators.Host)!;
                emulatorRow = entries.Count;
                entries.Add(new("play", "Emulator", EmulatorChoiceMenu.Value(current,
                    EmulatorCatalog.Match(emulatorChoices, _svc.Settings.EmulatorForGame(rom.Id)) is not null,
                    EmulatorCatalog.Match(emulatorChoices, _svc.Settings.EmulatorForPlatform(slugNow)) is not null, forGame: true)));
            }
            int resumeRow = -1;
            if (emulator is not null)
            {
                resumeRow = entries.Count;
                entries.Add(new("play", "Resume point", ResumeMenu.GameValue(resume)));
            }
            bool isWii = WiiPointerMenu.IsWii(rom.PlatformSlug);
            int pointerRow = -1;
            if (isWii)
            {
                pointerRow = entries.Count;
                entries.Add(new("play", "Wii pointer", WiiPointerMenu.Value(_svc.Settings.WiiPointerFor(rom.Id))));
            }
            EmulatorSettingsMenu emuSettings = new(_svc, _host);
            int optionsRow = -1;
            int textRow = -1;
            string platformSlug = rom.PlatformSlug ?? "";
            if (emulator is not null)
            {
                if (emuSettings.OptionsRowValue(emulator, platformSlug, rom.Id) is { } summary)
                {
                    optionsRow = entries.Count;
                    entries.Add(new("menu", "Emulator options", summary));
                }
                textRow = entries.Count;
                entries.Add(new("menu", "Extra arguments", emuSettings.TextRowValue(emulator, platformSlug, rom.Id)));
            }
            // On this computer only: delete its saved progress, or the downloaded game (rows appear only when there is something to delete).
            GameDataMenu gameData = new(_svc, _host);
            int saveRow = -1;
            int removeRow = -1;
            List<SaveItem> localSaves = (await gameData.LocalSavesAsync(rom)).Items;
            if (localSaves.Count > 0)
            {
                saveRow = entries.Count;
                entries.Add(new("back", "Delete local save", "Start this game over on this computer; a backup is kept", Danger: true));
            }
            int downloadRow = -1;
            if (_svc.Cache.IsRomCached(rom))
            {
                removeRow = entries.Count;
                entries.Add(new("back", "Remove downloaded game", "Frees disk space; it downloads again when played", Danger: true));
            }
            else
            {
                downloadRow = entries.Count;   // fetch it now, so it starts at once when played
                string size = Format.Bytes(rom.FsSizeBytes);
                entries.Add(new("download", "Download game", size.Length > 0 ? $"{size} · starts at once when played" : "Starts at once when played"));
            }
            int updatesRow = -1;
            if (GameUpdatesMenu.Applies(emulator))
            {
                updatesRow = entries.Count;
                entries.Add(new("download", "Game updates", "Check Sony's servers for patches and install them in RPCS3"));
            }
            int pick = await _host.ShowMenuAsync("Options", entries,
                g.Title + (entries.Count > 6 ? " · progress is saved to your RomM server, the other settings on this computer" : " · progress is saved to your RomM server"));
            if (pick < 0) return;

            if (pick == updatesRow) { await new GameUpdatesMenu(_svc, _host).ShowAsync(rom); continue; }
            if (pick == downloadRow) { await DownloadGameAsync(g); continue; }
            if (pick == saveRow) { await gameData.RemoveLocalSaveAsync(rom); continue; }
            if (pick == removeRow)
            {
                if (await gameData.RemoveGameAsync(rom)) { g.Cached = false; UpdateChips(); }
                continue;
            }

            if (pick == emulatorRow)
            {
                await new EmulatorChoiceMenu(_svc, _host).ChooseForGameAsync(rom);
                continue;   // nothing to send to the server
            }

            if (pick == optionsRow && emulator is not null)
            {
                await emuSettings.ShowOptionsAsync(emulator, platformSlug, rom.Id, g.Title);
                continue;   // nothing to send to the server
            }
            if (pick == textRow && emulator is not null)
            {
                await emuSettings.EditTextAsync(emulator, platformSlug, rom.Id, g.Title, platformSlug);
                continue;
            }

            if (pick == resumeRow)
            {
                if (!resume.Available)
                {
                    await _host.ChoiceAsync("Resume point isn't available", ResumeMenu.WhyNot(resume), "OK");
                    continue;
                }
                ResumeStatus platformLevel = ResumePolicy.Resolve(_svc.Settings, emulator, _svc.Emulators.Host, rom.PlatformSlug ?? "", -1);   // what the platform alone says
                int chosen = await _host.ShowMenuAsync("Resume point", ResumeMenu.GameChoices(_svc.Settings.ResumeForGame(rom.Id), platformLevel),
                    ResumeMenu.Explain(resume));
                if (chosen >= 0)
                {
                    _svc.Settings.SetResumeForGame(rom.Id, ResumeMenu.Choices[chosen]);
                    _svc.SaveSettings();
                }
                continue;   // nothing to send to the server
            }

            if (pick == pointerRow)
            {
                WiiPointerMode current = _svc.Settings.WiiPointerFor(rom.Id);
                int chosen = await _host.ShowMenuAsync("Wii pointer", WiiPointerMenu.Entries(current),
                    "How the cursor is moved. Right stick works on any controller; Motion needs one with motion sensors.");
                if (chosen >= 0)
                {
                    _svc.Settings.SetWiiPointer(rom.Id, WiiPointerMenu.Modes[chosen]);
                    _svc.SaveSettings();
                }
                continue;   // nothing to send to the server
            }

            RomUserWrite w = new()
            {
                IsMainSibling = u.IsMainSibling, Backlogged = u.Backlogged, NowPlaying = u.NowPlaying, Hidden = u.Hidden,
                Rating = u.Rating, Difficulty = u.Difficulty, Completion = u.Completion, Status = u.Status,
            };
            switch (pick)
            {
                case 0:
                {
                        List<MenuEntry> choices = RomStatus.All.Select(x => new MenuEntry(x == u.Status ? "check" : "status", RomStatus.Display(x))).ToList();
                    choices.Add(new MenuEntry("back", "Clear status"));
                        int c = await _host.ShowMenuAsync("Status", choices, null);
                    if (c < 0) continue;
                    w.Status = c < RomStatus.All.Count ? RomStatus.All[c] : null;
                    if (w.Status == RomStatus.Completed100) w.Completion = 100;
                    break;
                }
                case 1:
                {
                        int[] steps = new[] { 0, 10, 25, 50, 75, 90, 100 };
                        int c = await _host.ShowMenuAsync("Completion", steps.Select(x => new MenuEntry(x == u.Completion ? "check" : "progress", $"{x}%")).ToList(), null);
                    if (c < 0) continue;
                    w.Completion = steps[c];
                    break;
                }
                case 2:
                case 3:
                {
                        int current = pick == 2 ? u.Rating : u.Difficulty;
                        int c = await _host.ShowMenuAsync(pick == 2 ? "Rating" : "Difficulty",
                        Enumerable.Range(0, 11).Select(x => new MenuEntry(x == current ? "check" : "status", x == 0 ? "Not set" : $"{x} / 10")).ToList(), null);
                    if (c < 0) continue;
                    if (pick == 2) w.Rating = c; else w.Difficulty = c;
                    break;
                }
                case 4: w.Backlogged = !u.Backlogged; break;
                case 5: w.NowPlaying = !u.NowPlaying; break;
            }

            try
            {
                RommApiClient client = _svc.Client ?? throw new InvalidOperationException("Not connected to your server.");
                RommRomUser? saved = await client.UpdateRomPropsAsync(rom.Id, w, updateLastPlayed: false);
                await _svc.Library.ApplyRomUserAsync(rom.Id, saved ?? ToRecord(w, u));
                _svc.NotifyStatsChanged();
            }
            catch (Exception ex)
            {
                await _host.ShowProblemAsync("Couldn't save to your server", ex.Message);
            }
        }
    }

    private static RommRomUser ToRecord(RomUserWrite w, RommRomUser old) => new()
    {
        Id = old.Id, LastPlayed = old.LastPlayed, IsMainSibling = w.IsMainSibling, Backlogged = w.Backlogged, NowPlaying = w.NowPlaying,
        Hidden = w.Hidden, Rating = w.Rating, Difficulty = w.Difficulty, Completion = w.Completion, Status = w.Status,
    };

    private async Task PlaySelectedAsync()
    {
        if (Selected is { } g) await _host.PlayAsync(g.Rom);
    }

    // ------------------------------------------------------------------ navigation

    private void Move(int delta)
    {
        if (_list.ItemCount == 0) return;
        _list.SelectedIndex = Math.Clamp(Math.Max(0, _list.SelectedIndex) + delta, 0, _list.ItemCount - 1);
        _list.ScrollIntoView(_list.SelectedItem!);
    }

    private void JumpLetter(int dir)
    {
        if (_list.ItemCount == 0 || _list.ItemsSource is not IReadOnlyList<GameItem> items) return;
        static char Initial(GameItem g) => g.Title.Length == 0 ? '#' : char.IsLetter(g.Title[0]) ? char.ToUpperInvariant(g.Title[0]) : '#';
        int i = Math.Max(0, _list.SelectedIndex);
        char start = Initial(items[i]);
        if (dir > 0)
        {
            while (i < items.Count - 1 && Initial(items[i]) == start) i++;
        }
        else
        {
            while (i > 0 && Initial(items[i]) == start) i--;           // leave current letter
            char letter = Initial(items[i]);
            while (i > 0 && Initial(items[i - 1]) == letter) i--;      // go to start of previous letter
        }
        _list.SelectedIndex = i;
        _list.ScrollIntoView(_list.SelectedItem!);
    }

    public bool Handle(InputAction action)
    {
        bool searching = IsSearching;
        switch (action)
        {
            case InputAction.Right:
                // On a game with a long description, Right goes to "Read the full description" (Left or Back comes back).
                if (!searching && !_onReadMore && Selected is { } withText && IsLong(withText.Rom)) { SetReadMoreFocus(true); return true; }
                return _onReadMore;
            case InputAction.Left:
                if (!_onReadMore) return false;
                SetReadMoreFocus(false);
                return true;
            case InputAction.Up:
                if (_onReadMore) SetReadMoreFocus(false);
                if (searching && _suggestPanel.IsVisible) { MoveSuggestion(-1); return true; }
                if (IsTopLevel && _list.SelectedIndex <= 0) return false;   // up from the first game reaches the tab bar
                if (searching) HideSearch(false);
                Move(-1);
                return true;
            case InputAction.Down:
                if (_onReadMore) SetReadMoreFocus(false);
                if (searching && _suggestPanel.IsVisible) { MoveSuggestion(1); return true; }
                if (searching) HideSearch(false);
                Move(1);
                return true;
            case InputAction.PageLeft:
                if (IsTopLevel) return false;   // the shoulder buttons change page here
                JumpLetter(-1); return true;
            case InputAction.PageRight:
                if (IsTopLevel) return false;
                JumpLetter(1); return true;
            case InputAction.Search:
                // Controller: the on-screen keyboard. Keyboard/mouse: type straight into the box (with the dropdown).
                if (_host.UsingController) _ = EditWithKeyboardAsync(); else ShowSearch();
                return true;
            case InputAction.Options:
                if (Selected is { } sel) _ = EditProgressAsync(sel);
                return true;
            case InputAction.Accept:
                if (_onReadMore && Selected is { } reading) { _ = ShowDescriptionAsync(reading.Rom); return true; }
                if (searching)
                {
                    if (_suggestPanel.IsVisible && _suggestList.SelectedItem is Suggestion s) PickSuggestion(s); else HideSearch(false);
                }
                else _ = PlaySelectedAsync();
                return true;
            case InputAction.Back:
                if (_onReadMore) { SetReadMoreFocus(false); return true; }
                // Back first clears an active search, then leaves the list.
                if (searching || (_searchBox.Text ?? "").Length > 0) { HideSearch(true); return true; }
                if (IsTopLevel) return false;   // the main window takes Back from a main page
                _host.GoBack();
                return true;
            case InputAction.Soundtrack:
                if (Selected is { HasSoundtrack: true } game) { _ = ToggleSoundtrackAsync(game); return true; }
                return false;   // no soundtrack here: let the main window pause/resume whatever is playing
        }
        return false;
    }
}
