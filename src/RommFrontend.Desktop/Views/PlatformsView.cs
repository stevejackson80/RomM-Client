using RommFrontend.Desktop.Services;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One platform tile.</summary>
public sealed class PlatformItem : INotifyPropertyChanged
{
    private Bitmap? _icon;
    private bool _selected;

    public PlatformItem(RommPlatform platform, int gameCount, int downloaded, string emulatorText)
    {
        Platform = platform;
        GameCount = gameCount;
        Downloaded = downloaded;
        EmulatorText = emulatorText;
        AccentColor = Palette.ParseAccent(PlatformStyle.AccentHex(platform.Slug, platform.FamilyName));
        AccentBrush = Palette.Brush(AccentColor);
    }

    public RommPlatform Platform { get; }
    public int GameCount { get; }
    public int Downloaded { get; }
    public string EmulatorText { get; }
    public Color AccentColor { get; }
    public IBrush AccentBrush { get; }

    public string Title => Platform.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public string CountText => GameCount == 1 ? "1 game" : $"{GameCount} games";

    public string Subtitle => string.Join("  ·  ", new[]
    {
        Platform.FamilyName,
        Platform.Generation is > 0 ? $"Generation {Platform.Generation}" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public Bitmap? Icon
    {
        get => _icon;
        set { _icon = value; Raise(nameof(Icon)); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>The Platforms page: a grid of platform tiles with a detail panel for the highlighted one.</summary>
public sealed class PlatformsView : UserControl, IView, IReloadable
{
    private const int FanSize = 5;

    private sealed class FanSlot
    {
        public required Border Frame { get; init; }
        public required Image Picture { get; init; }
        public required TextBlock Label { get; init; }
    }

    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly List<FanSlot> _fan = new();
    private readonly Canvas _fanCanvas = new() { Margin = new Thickness(0, 16, 0, 0) };
    // The platforms, under a heading per manufacturer. The tiles are plain controls; _items and _tileControls run in the same
    // (display) order, and the arrow keys move between tiles by where they are on screen.
    private readonly ScrollViewer _scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly StackPanel _groups = new();
    private readonly List<PlatformItem> _items = new();
    private readonly List<Control> _tileControls = new();
    private readonly Dictionary<int, Control> _headerAbove = new();   // item index -> the heading above it, for the first tile of a group
    private int _selectedPlatformId = -1;
    private readonly Border _backdrop = new() { IsHitTestVisible = false };
    private readonly Border _hero = new() { CornerRadius = new CornerRadius(24), Margin = new Thickness(0, 0, 0, 8), ClipToBounds = true };
    private readonly TextBlock _heroInitial = new() { FontSize = 56, FontWeight = FontWeight.Bold, Opacity = 0.3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg };
    private readonly Image _heroIcon = new() { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
    private readonly TextBlock _heroTitle = new() { FontSize = 34, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, MaxHeight = 90, Foreground = Palette.Fg };
    private readonly TextBlock _heroSub = new() { FontSize = 16, Margin = new Thickness(0, 4, 0, 0), Foreground = Palette.Muted };
    private readonly TextBlock _statGames = Stat(), _statDownloaded = Stat(), _statBios = Stat();
    private readonly TextBlock _statGamesLabel = StatLabel("games"), _statBiosLabel = StatLabel("BIOS files");
    private readonly TextBlock _heroEmu = new() { FontSize = 14, Foreground = Palette.Fg, TextWrapping = TextWrapping.Wrap };
    private readonly HintBar _heroHint = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _emptyText = new() { FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Foreground = Palette.Fg };
    private CancellationTokenSource? _iconCts, _heroCts;
    private PlatformItem? _heroItem;
    private int _tileIndex;
    private int _fanCount;
    private InputSource _device = InputSource.KeyboardMouse;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Page", Glyph.PageLeft, Glyph.PageRight),
        new("Options", Glyph.Options),
        new("Menu", Glyph.Menu),
        new("Home", Glyph.Back),
    ];

    private static TextBlock Stat() => new() { FontSize = 40, FontWeight = FontWeight.Bold, Foreground = Palette.Fg };
    private static TextBlock StatLabel(string text) => new() { Text = text, FontSize = 15, Foreground = Palette.Muted };

    public PlatformsView(AppServices svc, MainWindow host)
    {
        _svc = svc;
        _host = host;

        _scroller.Content = _groups;

        _backdrop.Background = Palette.Glow(Palette.AccentColor, 0x40);
        _hero.Background = Palette.HeroFill(Palette.AccentColor, 0x80);
        _hero.Child = BuildHero();

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,560"), Margin = new Thickness(48, 16, 48, 12) };
        columns.Children.Add(_scroller);
        Grid.SetColumn(_hero, 2);
        columns.Children.Add(_hero);
        Content = new Grid { Children = { _backdrop, columns, _emptyText } };

        BuildFan();
        _fanCanvas.SizeChanged += (_, _) => LayoutFan(_fanCount);
    }

    private Control BuildHero()
    {
        var iconBox = new Border
        {
            Width = 116, Height = 116, CornerRadius = new CornerRadius(24), Background = Palette.Hex("#26000000"), Margin = new Thickness(0, 0, 22, 0),
            Child = new Grid { Children = { _heroInitial, _heroIcon } },
        };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        top.Children.Add(iconBox);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _heroTitle, _heroSub } };
        Grid.SetColumn(titles, 1);
        top.Children.Add(titles);

        var stats = new UniformGrid { Columns = 3, Margin = new Thickness(0, 24, 0, 0) };
        stats.Children.Add(new StackPanel { Children = { _statGames, _statGamesLabel } });
        stats.Children.Add(new StackPanel { Children = { _statDownloaded, StatLabel("downloaded") } });
        stats.Children.Add(new StackPanel { Children = { _statBios, _statBiosLabel } });

        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(_heroHint, Dock.Right);
        bottom.Children.Add(_heroHint);
        bottom.Children.Add(new Border
        {
            Background = Palette.Hex("#33000000"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 5), HorizontalAlignment = HorizontalAlignment.Left,
            Child = _heroEmu,
        });

        var grid = new Grid { Margin = new Thickness(30, 28, 30, 22), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        grid.Children.Add(top);
        Grid.SetRow(stats, 1);
        grid.Children.Add(stats);
        Grid.SetRow(_fanCanvas, 2);
        grid.Children.Add(_fanCanvas);
        Grid.SetRow(bottom, 3);
        grid.Children.Add(bottom);
        return grid;
    }

    /// <summary>Platform card: accent bar, tinted wash, and a selection ring.</summary>
    private static Control BuildTile(PlatformItem p)
    {
        var wash = new Border { CornerRadius = new CornerRadius(16), Background = p.AccentBrush, Opacity = 0, IsHitTestVisible = false,
            Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(150) }] };
        var ring = new Border { CornerRadius = new CornerRadius(16), BorderBrush = p.AccentBrush, BorderThickness = new Thickness(3), Opacity = 0,
            Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }] };
        var bar = new Border { Width = 6, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14), CornerRadius = new CornerRadius(3), Background = p.AccentBrush, Opacity = 0.95 };

        var icon = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(6), Source = p.Icon };
        var iconBox = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(14), Background = Palette.Hex("#14000000"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Child = new Grid { Children = { new TextBlock { Text = p.Initial, FontSize = 34, FontWeight = FontWeight.Bold, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg }, icon } },
        };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = p.Title, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 68, Foreground = Palette.Fg },
                new TextBlock { Text = p.CountText, FontSize = 16, Margin = new Thickness(0, 3, 0, 0), FontWeight = FontWeight.SemiBold, Foreground = p.AccentBrush },
            },
        };
        var inner = new Grid { Margin = new Thickness(26, 0, 16, 0), ColumnDefinitions = new ColumnDefinitions("88,*") };
        inner.Children.Add(iconBox);
        Grid.SetColumn(text, 1);
        inner.Children.Add(text);

        var card = new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(16), RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            Child = new Grid { Children = { wash, ring, bar, inner } },
        };
        var root = new Grid { Width = 366, Height = 116, Margin = new Thickness(8), Children = { card } };

        void Sync()
        {
            ring.Opacity = p.Selected ? 1 : 0;
            wash.Opacity = p.Selected ? 0.2 : 0;
            card.RenderTransform = p.Selected ? new ScaleTransform(1.04, 1.04) : null;
            icon.Source = p.Icon;
        }
        void OnChanged(object? s, PropertyChangedEventArgs e) => Dispatcher.UIThread.Post(Sync);
        root.AttachedToVisualTree += (_, _) => { p.PropertyChanged += OnChanged; Sync(); };
        root.DetachedFromVisualTree += (_, _) => p.PropertyChanged -= OnChanged;
        return root;
    }

    public void OnDeviceChanged(InputSource device)
    {
        _device = device;
        _emptyText.Text = EmptyLibraryText.Games(device, _host.IsSyncing);
        _heroHint.Render([new("Browse", Glyph.Confirm)], device);
    }

    public void OnShown() => Reload();

    // ------------------------------------------------------------------ data

    public void Reload()
    {
        var snap = _svc.Library.Current;
        var roms = snap?.Roms ?? new();
        var platforms = snap?.Platforms ?? new();

        var counts = roms.GroupBy(r => r.PlatformId).ToDictionary(g => g.Key, g => g.Count());
        var downloaded = roms.Where(r => _svc.Cache.IsRomCached(r)).GroupBy(r => r.PlatformId).ToDictionary(g => g.Key, g => g.Count());

        _items.Clear();
        _tileControls.Clear();
        _headerAbove.Clear();
        _groups.Children.Clear();
        foreach (var group in PlatformGrouping.Group(platforms))
        {
            var header = BuildGroupHeader(group, first: _groups.Children.Count == 0);
            var wrap = new WrapPanel();
            for (var i = 0; i < group.Platforms.Count; i++)
            {
                var p = group.Platforms[i];
                var item = new PlatformItem(p, counts.GetValueOrDefault(p.Id), downloaded.GetValueOrDefault(p.Id), EmulatorText(p));
                item.PropertyChanged += OnItemChanged;
                var tile = BuildTile(item).Hand();
                tile.PointerReleased += (_, e) =>
                {
                    if (e.InitialPressMouseButton != MouseButton.Left) return;
                    e.Handled = true;
                    SelectTile(_items.IndexOf(item));
                    Open();
                };
                if (i == 0) _headerAbove[_items.Count] = header;
                _items.Add(item);
                _tileControls.Add(tile);
                wrap.Children.Add(tile);
            }
            _groups.Children.Add(header);
            _groups.Children.Add(wrap);
        }

        _heroItem = null;   // force the hero panel to refresh for the new items
        var keep = _items.FindIndex(i => i.Platform.Id == _selectedPlatformId);   // stay on the same platform if it is still there
        SelectTile(_items.Count == 0 ? -1 : keep >= 0 ? keep : Math.Clamp(_tileIndex, 0, _items.Count - 1));
        // The tiles were just rebuilt and have no size yet, so that scroll did nothing: scroll again once they are laid out.
        Dispatcher.UIThread.Post(() =>
        {
            if (_tileIndex >= 0 && _tileIndex < _tileControls.Count) SelectTile(_tileIndex);
        }, DispatcherPriority.Loaded);

        var any = _items.Count > 0;
        _emptyText.Text = EmptyLibraryText.Games(_device, _host.IsSyncing);
        _emptyText.IsVisible = !any;
        _hero.IsVisible = any;
        _scroller.IsVisible = any;
        _ = LoadIconsAsync(_items.ToList());
    }

    /// <summary>The manufacturer's name above its platforms, with a bar in its colour.</summary>
    private static Control BuildGroupHeader(PlatformGroup group, bool first)
    {
        var colour = Palette.Brush(Palette.ParseAccent(PlatformStyle.AccentHex(group.Manufacturer, group.Manufacturer)));
        var count = group.Platforms.Count;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(10, first ? 0 : 22, 0, 2),
            Children =
            {
                new Border { Width = 5, Height = 26, CornerRadius = new CornerRadius(3), Background = colour, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = group.Manufacturer, FontSize = 26, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = count == 1 ? "1 platform" : $"{count} platforms", FontSize = 15, Foreground = Palette.Muted, Margin = new Thickness(14, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center },
            },
        };
    }

    /// <summary>Which emulator plays a platform. Starting games is only built for Windows so far.</summary>
    private string EmulatorText(RommPlatform p)
    {
        var req = _svc.Emulators.GetRequirement(p.Slug);
        return req is null ? "No emulator available"
             : req.Installed ? $"Plays with {req.Emulator.Name}"
             : $"Needs {req.Emulator.Name} (download it from Options, or it installs on first play)";
    }

    private async Task LoadIconsAsync(List<PlatformItem> items)
    {
        _iconCts?.Cancel();
        _iconCts = new CancellationTokenSource();
        var ct = _iconCts.Token;
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) return;
            try
            {
                var file = await _svc.Cache.GetPlatformIconAsync(item.Platform, ct);
                if (file != null && Images.LoadFull(file) is { } bmp) item.Icon = bmp;
            }
            catch (Exception) { /* a missing icon just leaves the letter placeholder */ }
        }
    }

    // ------------------------------------------------------------------ hero panel

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender == _heroItem && e.PropertyName == nameof(PlatformItem.Icon))
            Dispatcher.UIThread.Post(() => _heroIcon.Source = _heroItem?.Icon);
    }

    private void ShowHero(PlatformItem p)
    {
        if (ReferenceEquals(p, _heroItem)) return;
        _heroItem = p;

        _heroTitle.Text = p.Title;
        _heroSub.Text = p.Subtitle;
        _heroInitial.Text = p.Initial;
        _heroIcon.Source = p.Icon;
        _statGames.Text = p.GameCount.ToString();
        _statDownloaded.Text = p.Downloaded.ToString();
        _statBios.Text = p.Platform.Firmware.Count.ToString();
        _statGamesLabel.Text = p.GameCount == 1 ? "game" : "games";
        _statBiosLabel.Text = p.Platform.Firmware.Count == 1 ? "BIOS file" : "BIOS files";
        _heroEmu.Text = p.EmulatorText;
        _heroHint.Render([new("Browse", Glyph.Confirm)], _device);

        // Tint the backdrop and the panel with the platform's colour.
        _backdrop.Background = Palette.Glow(p.AccentColor);
        _hero.Background = Palette.HeroFill(p.AccentColor, 0x95);

        _ = LoadFanAsync(p);
    }

    private void BuildFan()
    {
        for (var i = 0; i < FanSize; i++)
        {
            var picture = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 };
            var label = new TextBlock
            {
                FontSize = 15, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(10), Foreground = Palette.Fg,
            };
            var frame = new Border
            {
                CornerRadius = new CornerRadius(10), Background = Palette.Hex("#40000000"), ClipToBounds = true, IsVisible = false,
                BoxShadow = BoxShadows.Parse("0 6 22 0 #80000000"),
                Child = new Grid { Children = { label, picture } },
            };
            _fanCanvas.Children.Add(frame);
            _fan.Add(new FanSlot { Frame = frame, Picture = picture, Label = label });
        }
    }

    /// <summary>Fans <paramref name="count"/> covers around the centre of the canvas, middle one on top.</summary>
    private void LayoutFan(int count)
    {
        var width = _fanCanvas.Bounds.Width;
        var height = _fanCanvas.Bounds.Height;
        if (width < 10 || height < 10) return;
        var h = Math.Clamp(height * 0.62, 120, 330);
        var w = h * 0.72;
        const double sidePadding = 54;   // keeps the tilted outer cards inside the panel
        var step = Math.Min(w * 0.7, (width - 2 * sidePadding - w) / Math.Max(1, count - 1));

        for (var i = 0; i < _fan.Count; i++)
        {
            var slot = _fan[i];
            slot.Frame.IsVisible = i < count;
            if (i >= count) continue;

            var offset = i - (count - 1) / 2.0;
            slot.Frame.Width = w;
            slot.Frame.Height = h;
            slot.Frame.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
            slot.Frame.RenderTransform = new RotateTransform(offset * 6);
            Canvas.SetLeft(slot.Frame, width / 2 - w / 2 + offset * step);
            Canvas.SetTop(slot.Frame, (height - h) / 2 + 10 + offset * offset * 4);   // centred in the free space
            slot.Frame.ZIndex = 100 - (int)Math.Round(Math.Abs(offset) * 10);
        }
    }

    private async Task LoadFanAsync(PlatformItem p)
    {
        _heroCts?.Cancel();
        _heroCts = new CancellationTokenSource();
        var ct = _heroCts.Token;

        // Evenly spaced picks so the fan shows a spread of the platform's library, not just the first letters.
        var covered = (_svc.Library.Current?.Roms ?? new())
            .Where(r => r.PlatformId == p.Platform.Id && !string.IsNullOrEmpty(r.PathCoverSmall ?? r.UrlCover))
            .OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var picks = covered.Count <= FanSize
            ? covered
            : Enumerable.Range(0, FanSize).Select(i => covered[i * covered.Count / FanSize]).ToList();

        _fanCount = picks.Count;
        for (var i = 0; i < _fan.Count; i++)
        {
            _fan[i].Picture.Opacity = 0;
            _fan[i].Picture.Source = null;
            _fan[i].Label.Text = i < picks.Count ? picks[i].Title : "";
        }
        LayoutFan(_fanCount);

        try
        {
            await Task.Delay(140, ct);   // skip the work while the player is scrolling quickly
            await Task.WhenAll(picks.Select(async (rom, i) =>
            {
                var file = await _svc.Cache.GetCoverAsync(rom, ct);
                if (file is null || ct.IsCancellationRequested) return;
                if (Images.Load(file, 340) is not { } bmp) return;
                _fan[i].Picture.Source = bmp;
                _fan[i].Picture.Opacity = 1;
            }));
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* covers are decoration; never interrupt browsing for them */ }
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>The name of the highlighted platform (the tests read it).</summary>
    internal string? SelectedTitle => SelectedItem?.Title;

    private PlatformItem? SelectedItem => _tileIndex >= 0 && _tileIndex < _items.Count && _items[_tileIndex].Selected ? _items[_tileIndex] : null;

    private void SelectTile(int index)
    {
        foreach (var item in _items) item.Selected = false;
        if (index < 0 || index >= _items.Count) return;
        _tileIndex = index;
        _selectedPlatformId = _items[index].Platform.Id;
        _items[index].Selected = true;
        ShowHero(_items[index]);

        var tile = _tileControls[index];
        // The first tile of a group scrolls its heading into view too.
        if (_headerAbove.TryGetValue(index, out var header) && header.Bounds.Height > 0)
            tile.BringIntoView(new Rect(0, -(header.Bounds.Height + 22), tile.Bounds.Width, tile.Bounds.Height + header.Bounds.Height + 22));
        else
            tile.BringIntoView();
    }

    private Rect TileRect(int index)
    {
        var control = _tileControls[index];
        var at = control.TranslatePoint(default, _groups) ?? default;
        return new Rect(at, control.Bounds.Size);
    }

    /// <summary>The tile above or below the selected one, by where the tiles are on screen: the nearest row, and in it the closest column.</summary>
    private int Neighbour(int direction)
    {
        var from = _tileIndex;
        if (from < 0 || from >= _items.Count) return -1;
        var here = TileRect(from);
        const double sameRow = 12;

        var candidates = Enumerable.Range(0, _items.Count)
            .Where(i => i != from)
            .Select(i => (Index: i, Rect: TileRect(i)))
            .Where(c => direction > 0 ? c.Rect.Top > here.Top + sameRow : c.Rect.Top < here.Top - sameRow)
            .ToList();
        if (candidates.Count == 0) return -1;

        var rowTop = candidates.OrderBy(c => Math.Abs(c.Rect.Top - here.Top)).First().Rect.Top;
        var centre = here.Center.X;
        return candidates.Where(c => Math.Abs(c.Rect.Top - rowTop) <= sameRow)
                         .OrderBy(c => Math.Abs(c.Rect.Center.X - centre)).First().Index;
    }

    private bool OnTopRow => Neighbour(-1) < 0;

    /// <summary>A platform's settings: which emulator plays it, and whether its games keep resume points.</summary>
    /// <summary>The value beside a platform's "Emulator" row: what plays it, or why nothing does.</summary>
    private string PlatformEmulatorValue(string slug)
    {
        var valid = EmulatorCatalog.ChoicesFor(slug, _svc.Emulators.Host);
        if (valid.Count == 0) return "None for this system";
        var current = EmulatorCatalog.Resolve(slug, null, _svc.Settings.EmulatorForPlatform(slug), _svc.Emulators.Host)!;
        return EmulatorChoiceMenu.Value(current, chosenForGame: false, chosenForPlatform: EmulatorCatalog.Match(valid, _svc.Settings.EmulatorForPlatform(slug)) is not null, forGame: false);
    }

    private async Task ShowOptionsAsync(PlatformItem item)
    {
        var slug = item.Platform.Slug;
        while (true)
        {
            var emulator = ResumeMenu.EmulatorFor(_svc, slug);
            var choice = _svc.Settings.ResumeForPlatform(slug);
            // romId -1: no game, so this is what the platform alone decides
            var resume = ResumePolicy.Resolve(_svc.Settings, emulator, _svc.Emulators.Host, slug, -1);
            var entries = new List<MenuEntry>
            {
                new("play", "Emulator", PlatformEmulatorValue(slug)),
                new("play", "Resume points", ResumeMenu.PlatformValue(resume, choice)),
                new("menu", "Controller", ControllerConfigDialog.Summary(ControllerMap.Changed(_svc.Settings, _host.ActivePad, slug), _host.ActivePad is not null)),
            };
            var settings = new EmulatorSettingsMenu(_svc, _host);
            var optionsRow = -1;
            var textRow = -1;
            if (emulator is not null)
            {
                if (settings.OptionsRowValue(emulator, slug, 0) is { } summary)
                {
                    optionsRow = entries.Count;
                    entries.Add(new("menu", "Emulator options", summary));
                }
                textRow = entries.Count;
                entries.Add(new("menu", "Extra arguments", settings.TextRowValue(emulator, slug, 0)));
            }
            // An emulator that is not on this computer yet can be downloaded now, so the first game does not have to wait for it.
            var needs = _svc.Emulators.GetRequirement(slug);
            var downloadRow = -1;
            if (needs is { Installed: false })
            {
                downloadRow = entries.Count;
                entries.Add(new("download", $"Download {EmulatorName(needs)}", _svc.Emulators.DownloadSize(needs)));
            }
            // One that is installed can be checked for a newer build (the main menu checks every emulator at once).
            var updateRow = -1;
            if (needs is { Installed: true })
            {
                updateRow = entries.Count;
                entries.Add(new("download", "Check for emulator update", EmulatorName(needs)));
            }
            var pick = await _host.ShowMenuAsync("Options", entries,
                item.Title + " · these apply to every game here unless a game has its own choice");
            if (pick < 0) return;
            if (pick == 2)
            {
                await _host.ShowControllerConfigAsync(slug, item.Title, emulator?.ShortName, emulator is null || ControllerSupport.Uses(emulator.Id));
                continue;
            }
            if (pick == downloadRow && needs is not null)
            {
                await DownloadEmulatorAsync(item, needs);
                continue;
            }
            if (pick == updateRow)
            {
                await _host.EmulatorUpdates.CheckPlatformAsync(slug, item.Title);
                continue;
            }
            if (pick == optionsRow && emulator is not null)
            {
                await settings.ShowOptionsAsync(emulator, slug, 0, item.Title);
                continue;
            }
            if (pick == textRow && emulator is not null)
            {
                await settings.EditTextAsync(emulator, slug, 0, null, item.Title);
                continue;
            }
            if (pick == 0)
            {
                await new EmulatorChoiceMenu(_svc, _host).ChooseForPlatformAsync(slug, item.Title);
                continue;
            }
            if (pick != 1) continue;

            if (!resume.Available)
            {
                await _host.ChoiceAsync("Resume points aren't available", ResumeMenu.WhyNot(resume), "OK");
                continue;
            }
            var chosen = await _host.ShowMenuAsync("Resume points", ResumeMenu.PlatformChoices(choice), ResumeMenu.Explain(resume));
            if (chosen < 0) continue;
            _svc.Settings.SetResumeForPlatform(slug, ResumeMenu.Choices[chosen]);
            _svc.SaveSettings();
        }
    }

    /// <summary>"RetroArch · Genesis Plus GX": the emulator and, for RetroArch, the core this platform uses.</summary>
    private static string EmulatorName(EmulatorRequirement req) =>
        req.Core is { } core ? $"{req.Emulator.Name} · {PlatformCatalog.CoreLabel(core)}" : req.Emulator.Name;

    /// <summary>Downloads and sets up the platform's emulator now (the same install a first game would do), after asking.</summary>
    private async Task DownloadEmulatorAsync(PlatformItem item, EmulatorRequirement req)
    {
        var what = EmulatorName(req);
        var go = await _host.ChoiceAsync("Download emulator?",
            $"{what} ({_svc.Emulators.DownloadSize(req)}) will be downloaded from its official source and set up, ready for {item.Title}.",
            0, ["Download", "Cancel"]);
        if (go != 0) return;

        using var install = _host.BeginProgress($"Installing {req.Emulator.Name}");
        try { await _svc.Emulators.InstallAsync(req, install, install.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            install.Dispose();
            await _host.ShowProblemAsync("Couldn't install the emulator", ex.Message, new ProblemInfo(item.Title, EmulatorName(req)));
            return;
        }
        install.Dispose();
        Reload();   // "Plays with ..." instead of "Needs ..."
        await _host.ChoiceAsync("Emulator ready",
            $"{what} is installed. A game still has to be downloaded before it can start: press play on it, or use Download game in its Options to get it ready.", "OK");
    }

    private void Open()
    {
        if (SelectedItem is { } p) _host.Navigate(new GamesView(_svc, _host, p.Platform));
    }

    public bool Handle(InputAction action)
    {
        if (_items.Count == 0) return false;
        switch (action)
        {
            case InputAction.Left: if (_tileIndex > 0) SelectTile(_tileIndex - 1); return true;
            case InputAction.Right: if (_tileIndex < _items.Count - 1) SelectTile(_tileIndex + 1); return true;
            case InputAction.Up:
                if (Neighbour(-1) is var up and >= 0) { SelectTile(up); return true; }
                return false;   // up from the first row reaches the tab bar
            case InputAction.Down:
                if (Neighbour(1) is var down and >= 0) SelectTile(down);
                return true;
            case InputAction.Accept: Open(); return true;
            case InputAction.Options:
                if (SelectedItem is { } selected) _ = ShowOptionsAsync(selected);
                return true;
        }
        return false;   // the shoulder buttons, Back and Menu belong to the main window
    }
}
