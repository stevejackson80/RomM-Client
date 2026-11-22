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
using RommFrontend.Core.Audio;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>A game shown as a cover card on the Home page.</summary>
public sealed class CardItem : INotifyPropertyChanged
{
    private Bitmap? _cover;
    private bool _selected;

    public CardItem(RommRom rom, RommPlatform? platform, string? caption = null)
    {
        Rom = rom;
        Caption = caption ?? platform?.Title ?? "";
        AccentBrush = Palette.Brush(Palette.ParseAccent(PlatformStyle.AccentHex(platform?.Slug ?? "", platform?.FamilyName)));
    }

    public RommRom Rom { get; }
    public IBrush AccentBrush { get; }
    public string Title => Rom.Title;
    public string Caption { get; }
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";

    public Bitmap? Cover
    {
        get => _cover;
        set { _cover = value; Raise(nameof(Cover)); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>The Home page: library totals, then rows of games to carry on with, try next, or that were just added.</summary>
public sealed class HomeView : UserControl, IView, IReloadable
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly WrapPanel _statTiles = new() { Margin = new Thickness(0, 0, 0, 18) };
    private readonly ListBox _recent = NewRow(), _recommended = NewRow(), _added = NewRow();
    private readonly StackPanel _recentSection, _recommendedSection, _addedSection;
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden };
    private readonly TextBlock _emptyText = new() { FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Foreground = Palette.Fg };
    private readonly List<ListBox> _rows;
    private CancellationTokenSource? _coverCts;
    private CancellationTokenSource? _autoplayCts;
    private int _musicRomId = -1;   // the game whose soundtrack this page started
    private int _row, _col;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Page", Glyph.PageLeft, Glyph.PageRight),
        new("Quit", Glyph.Back),
    ];

    public HomeView(AppServices svc, MainWindow host)
    {
        _svc = svc;
        _host = host;
        _rows = [_recent, _recommended, _added];

        _recentSection = Section("Continue playing", _recent);
        _recommendedSection = Section("Recommended", _recommended);
        _addedSection = Section("Recently added", _added);

        StackPanel page = new() { Margin = new Thickness(48, 12, 48, 24), Children = { _statTiles, _recentSection, _recommendedSection, _addedSection } };
        _scroller.Content = page;
        Content = new Grid { Children = { _scroller, _emptyText } };

        foreach (ListBox list in _rows)
            list.AddHandler(PointerReleasedEvent, OnRowClick, RoutingStrategies.Tunnel);
    }

    private static ListBox NewRow() => new()
    {
        Classes = { "plain" }, SelectionMode = SelectionMode.Single,
        ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal }),
        ItemTemplate = new FuncDataTemplate<CardItem>((c, _) => c is null ? new Border() : BuildCard(c), supportsRecycling: false),
        [ScrollViewer.HorizontalScrollBarVisibilityProperty] = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
        [ScrollViewer.VerticalScrollBarVisibilityProperty] = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
    };

    private static StackPanel Section(string heading, ListBox list) => new()
    {
        IsVisible = false, Margin = new Thickness(0, 0, 0, 10),
        Children = { new TextBlock { Text = heading, FontSize = 22, FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 0, 0, 0), Foreground = Palette.Fg }, list },
    };

    /// <summary>A cover with its title and a line underneath (platform, or why it is suggested); ring in the platform's colour when selected.</summary>
    private static Control BuildCard(CardItem c)
    {
        Border ring = new()
        {
            CornerRadius = new CornerRadius(12), BorderBrush = c.AccentBrush, BorderThickness = new Thickness(3.5), Opacity = 0,
            Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }],
        };
        Image image = new() { Stretch = Stretch.UniformToFill, Source = c.Cover };
        Border card = new()
        {
            Width = 164, Height = 218, CornerRadius = new CornerRadius(12), Background = Palette.PanelHi, ClipToBounds = true,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            Child = new Grid
            {
                Children =
                {
                    new TextBlock { Text = c.Initial, FontSize = 52, FontWeight = FontWeight.Bold, Opacity = 0.2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg },
                    image, ring,
                },
            },
        };
        StackPanel root = new()
        {
            Width = 164, Margin = new Thickness(8, 8, 8, 2),
            Children =
            {
                card,
                new TextBlock { Text = c.Title, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(2, 7, 2, 0), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Fg },
                new TextBlock { Text = c.Caption, FontSize = 13, Margin = new Thickness(2, 1, 2, 0), TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Palette.Muted },
            },
        };

        void Sync()
        {
            ring.Opacity = c.Selected ? 1 : 0;
            card.RenderTransform = c.Selected ? new ScaleTransform(1.06, 1.06) : null;
            image.Source = c.Cover;
        }
        void OnChanged(object? s, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(Sync);
        root.AttachedToVisualTree += (_, _) => { c.PropertyChanged += OnChanged; Sync(); };
        root.DetachedFromVisualTree += (_, _) => c.PropertyChanged -= OnChanged;
        return root;
    }

    private InputSource _device = InputSource.KeyboardMouse;

    public void OnDeviceChanged(InputSource device)
    {
        _device = device;
        _emptyText.Text = EmptyLibraryText.Games(device, _host.IsSyncing);
    }

    public void OnShown() => Reload();

    private List<ListBox> Visible => _rows.Where(r => r.ItemCount > 0).ToList();

    // ------------------------------------------------------------------ data

    public void Reload()
    {
        LibrarySnapshot? snap = _svc.Library.Current;
        Dictionary<int, RommRom> byId = (snap?.AllRoms ?? Enumerable.Empty<RommRom>()).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        Dictionary<int, RommPlatform> platforms = (snap?.Platforms ?? new()).ToDictionary(p => p.Id);
        RommPlatform? PlatformOf(RommRom r) => platforms.GetValueOrDefault(r.PlatformId);

        List<CardItem> recent = _svc.History.Recent(14)
            .Where(e => byId.ContainsKey(e.RomId))
            .Select(e => byId[e.RomId])
            .Select(r => new CardItem(r, PlatformOf(r)))
            .ToList();

        List<CardItem> recommended = snap is null ? new() : LibraryViews.Recommended(snap, 20)
            .Select(x => new CardItem(x.Rom, PlatformOf(x.Rom), x.Recommendation.Why.Length > 0 ? x.Recommendation.Why : PlatformOf(x.Rom)?.Title ?? ""))
            .ToList();

        List<CardItem> added = snap is null ? new() : LibraryViews.RecentlyAdded(snap, 20)
            .Select(r => new CardItem(r, PlatformOf(r)))
            .ToList();

        Fill(_recent, _recentSection, recent);
        Fill(_recommended, _recommendedSection, recommended);
        Fill(_added, _addedSection, added);

        BuildStats(snap);
        bool empty = snap is null || snap.Roms.Count == 0;
        _emptyText.Text = EmptyLibraryText.Games(_device, _host.IsSyncing);
        _emptyText.IsVisible = empty;
        _scroller.IsVisible = !empty;

        Select(_row, _col);
        // The rows were just refilled; bring the selected card (and its row) into view again once laid out.
        Dispatcher.UIThread.Post(() =>
        {
            List<ListBox> vis = Visible;
            if (_row < 0 || _row >= vis.Count) return;
            if (vis[_row].SelectedItem is CardItem card) vis[_row].ScrollIntoView(card);
            (vis[_row].Parent as Control)?.BringIntoView();
            if (_row == 0) _scroller.ScrollToHome();
        }, DispatcherPriority.Loaded);
        _ = LoadCoversAsync(recent.Concat(recommended).Concat(added).ToList());
    }

    private static void Fill(ListBox list, Control section, List<CardItem> items)
    {
        list.ItemsSource = items;
        list.SelectedIndex = -1;
        section.IsVisible = items.Count > 0;
    }

    private void BuildStats(LibrarySnapshot? snap)
    {
        _statTiles.Children.Clear();
        if (snap is null) return;

        long played = snap.Roms.Sum(r => _svc.Stats.TotalMs(snap, r.Id));
        int downloaded = snap.Roms.Count(r => _svc.Cache.IsRomCached(r));
        RommStats? stats = snap.Stats;

        Tile((stats?.Roms ?? snap.Roms.Count).ToString("N0"), "games");
        Tile((stats?.Platforms ?? snap.Platforms.Count).ToString("N0"), "platforms");
        if (stats is { Saves: > 0 }) Tile(stats.Saves.ToString("N0"), "saves");
        if (stats is { States: > 0 }) Tile(stats.States.ToString("N0"), "save states");
        if (played > 0) Tile(StatsFormat.Duration(played), "played");
        if (downloaded > 0) Tile(downloaded.ToString("N0"), "downloaded", accent: true);
    }

    private void Tile(string value, string label, bool accent = false) =>
        _statTiles.Children.Add(new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 12), Margin = new Thickness(8, 0, 4, 8), MinWidth = 120,
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = value, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = accent ? Palette.Accent : Palette.Fg },
                    new TextBlock { Text = label, FontSize = 14, Foreground = Palette.Muted },
                },
            },
        });

    private async Task LoadCoversAsync(List<CardItem> items)
    {
        _coverCts?.Cancel();
        _coverCts = new CancellationTokenSource();
        CancellationToken ct = _coverCts.Token;
        foreach (CardItem item in items)
        {
            if (ct.IsCancellationRequested) return;
            if (item.Cover != null) continue;
            try
            {
                string? file = await _svc.Cache.GetCoverAsync(item.Rom, ct);
                if (file != null && !ct.IsCancellationRequested && Images.Load(file, 330) is { } bmp) item.Cover = bmp;
            }
            catch (Exception) { /* no cover: the initial placeholder stays */ }
        }
    }

    // ------------------------------------------------------------------ navigation

    private void Select(int row, int col)
    {
        List<ListBox> visible = Visible;
        if (visible.Count == 0) return;
        _row = Math.Clamp(row, 0, visible.Count - 1);
        ListBox list = visible[_row];
        _col = Math.Clamp(col, 0, list.ItemCount - 1);
        foreach (ListBox? other in _rows.Where(r => r != list)) Deselect(other);
        Deselect(list);
        list.SelectedIndex = _col;
        if (list.SelectedItem is CardItem item) { item.Selected = true; list.ScrollIntoView(item); }
        (list.Parent as Control)?.BringIntoView();
        if (_row == 0) _scroller.ScrollToHome();   // the totals sit above the first row
        ApplyAutoplay();
    }

    // ------------------------------------------------------------------ the music follows the selected game

    private CardItem? SelectedCard => _row < Visible.Count ? Visible[_row].SelectedItem as CardItem : null;

    /// <summary>
    /// Like the game list: moving to another game stops the old game's music at once, and a game with a soundtrack starts
    /// playing once it has stayed selected for a moment (so scrolling past stays silent).
    /// </summary>
    private void ApplyAutoplay()
    {
        _autoplayCts?.Cancel();
        SoundtrackPlayer player = _host.Soundtrack;
        CardItem? card = SelectedCard;

        if (SoundtrackAutoplay.ShouldStop(player.IsActive, player.Rom?.Id, card?.Rom.Id)) { player.Stop(); _musicRomId = -1; }
        if (card is null) return;

        bool hasSoundtrack = card.Rom.HasSoundtrack || RomFiles.Soundtrack(card.Rom).Count > 0;
        if (!SoundtrackAutoplay.ShouldStart(_svc.Settings.AutoplaySoundtrack, hasSoundtrack, stoppedByUser: false, alreadyPlaying: player.IsFor(card.Rom))) return;

        CancellationTokenSource cts = _autoplayCts = new CancellationTokenSource();
        _ = StartAutoplayAfterSettlingAsync(card, cts.Token);
    }

    private async Task StartAutoplayAfterSettlingAsync(CardItem card, CancellationToken ct)
    {
        try { await Task.Delay(SoundtrackAutoplay.Settle, ct); }
        catch (OperationCanceledException) { return; }

        // Still the selected game, this page still showing, and nothing (menu, keyboard, message) open on top of it?
        if (SelectedCard != card || _host.HasDialogOpen || ct.IsCancellationRequested || !this.IsAttachedToVisualTree()) return;
        if (!await EnsureSoundtrackFilesAsync(card.Rom) || SelectedCard != card || ct.IsCancellationRequested) return;
        _host.Soundtrack.Play(card.Rom);
        _musicRomId = card.Rom.Id;
    }

    /// <summary>Old snapshots may know a game has a soundtrack without listing the files; ask the server once (never with a message: this is automatic).</summary>
    private async Task<bool> EnsureSoundtrackFilesAsync(RommRom rom)
    {
        if (RomFiles.Soundtrack(rom).Count > 0) return true;
        if (_svc.Client is null) return false;
        try { rom.Files = (await _svc.Client.GetRomAsync(rom.Id)).Files; }
        catch (RommApiException) { return false; }
        return RomFiles.Soundtrack(rom).Count > 0;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _autoplayCts?.Cancel();
        // Leaving this page (another page, a game list, a game): the music it started goes with it.
        SoundtrackPlayer player = _host.Soundtrack;
        if (_musicRomId != -1 && player.IsActive && player.Rom?.Id == _musicRomId) player.Stop();
        _musicRomId = -1;
        base.OnDetachedFromVisualTree(e);
    }

    private static void Deselect(ListBox list)
    {
        foreach (CardItem item in list.Items.OfType<CardItem>()) item.Selected = false;
        list.SelectedIndex = -1;
    }

    private async Task ActivateAsync(ListBox list, CardItem item)
    {
        if (list == _recent)
        {
            await _host.PlayAsync(item.Rom);
            Reload();   // the game just played moves to the front of the row
            return;
        }

        LibrarySnapshot? snap = _svc.Library.Current;
        RommPlatform? platform = snap?.Platforms.FirstOrDefault(p => p.Id == item.Rom.PlatformId);
        if (platform is null) return;
        _host.Navigate(new GamesView(_svc, _host, GameListSource.ForPlatform(snap, platform, item.Rom.Id)));
    }

    private void OnRowClick(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not ListBox list || e.InitialPressMouseButton != MouseButton.Left) return;
        for (Visual? v = e.Source as Visual; v != null; v = v.GetVisualParent())
        {
            if (v is ListBoxItem { DataContext: CardItem item })
            {
                e.Handled = true;
                Select(Visible.IndexOf(list), list.Items.OfType<CardItem>().ToList().IndexOf(item));
                _ = ActivateAsync(list, item);
                return;
            }
        }
    }

    public bool Handle(InputAction action)
    {
        List<ListBox> visible = Visible;
        if (visible.Count == 0) return false;
        switch (action)
        {
            case InputAction.Left: Select(_row, _col - 1); return true;
            case InputAction.Right: Select(_row, _col + 1); return true;
            case InputAction.Up:
                if (_row == 0) return false;   // up from the first row reaches the tab bar
                Select(_row - 1, _col);
                return true;
            case InputAction.Down: Select(_row + 1, _col); return true;
            case InputAction.Accept:
                if (visible[_row].SelectedItem is CardItem item) _ = ActivateAsync(visible[_row], item);
                return true;
        }
        return false;
    }
}
