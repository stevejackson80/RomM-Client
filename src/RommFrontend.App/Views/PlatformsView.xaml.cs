using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;

namespace RommFrontend.App.Views;

internal static class Accent
{
    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}

public sealed class PlatformItem : INotifyPropertyChanged
{
    private ImageSource? _icon;

    public PlatformItem(RommPlatform platform, int gameCount, int downloaded, string emulatorText)
    {
        Platform = platform;
        GameCount = gameCount;
        Downloaded = downloaded;
        EmulatorText = emulatorText;
        AccentColor = Views.Accent.Parse(PlatformStyle.AccentHex(platform.Slug, platform.FamilyName));
        AccentBrush = Views.Accent.Brush(AccentColor);
    }

    public RommPlatform Platform { get; }
    public int GameCount { get; }
    public int Downloaded { get; }
    public string EmulatorText { get; }
    public Color AccentColor { get; }
    public Brush AccentBrush { get; }

    public string Title => Platform.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public string CountText => GameCount == 1 ? "1 game" : $"{GameCount} games";

    public string Subtitle => string.Join("  ·  ", new[]
    {
        Platform.FamilyName,
        Platform.Generation is > 0 ? $"Generation {Platform.Generation}" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class RecentItem : INotifyPropertyChanged
{
    private ImageSource? _cover;

    public RecentItem(RommRom rom, RommPlatform? platform)
    {
        Rom = rom;
        AccentBrush = Views.Accent.Brush(Views.Accent.Parse(PlatformStyle.AccentHex(platform?.Slug ?? "", platform?.FamilyName)));
    }

    public RommRom Rom { get; }
    public Brush AccentBrush { get; }
    public string Title => Rom.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";

    public ImageSource? Cover
    {
        get => _cover;
        set { _cover = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Cover))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class PlatformsView : UserControl, IView
{
    private enum Zone { Platforms, Recent }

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
    private readonly GradientStop _glow;
    private readonly GradientStop _heroTop;
    private CancellationTokenSource? _iconCts, _heroCts, _recentCts;
    private PlatformItem? _heroItem;
    private Zone _zone = Zone.Platforms;
    private int _tileIndex;
    private int _fanCount;
    private InputSource _device = InputSource.KeyboardMouse;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Menu", Glyph.Menu),
        new("Quit", Glyph.Back),
    ];

    public PlatformsView(AppServices svc, MainWindow host)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;

        // Backdrop glow and the hero panel's top tint are animated, so keep handles on their gradient stops.
        var bg = ((SolidColorBrush)FindResource("Bg")).Color;
        var panel = ((SolidColorBrush)FindResource("Panel")).Color;
        _glow = new GradientStop(Color.FromArgb(0x40, 0x58, 0xA6, 0xFF), 0);
        Backdrop.Fill = new RadialGradientBrush
        {
            Center = new Point(0.88, 0.0), GradientOrigin = new Point(0.88, 0.0), RadiusX = 1.05, RadiusY = 1.2,
            GradientStops = { _glow, new GradientStop(Color.FromArgb(0, bg.R, bg.G, bg.B), 1) },
        };
        _heroTop = new GradientStop(Color.FromArgb(0x80, 0x58, 0xA6, 0xFF), 0);
        Hero.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops = { _heroTop, new GradientStop(panel, 0.6), new GradientStop(panel, 1) },
        };

        BuildFan();
        Fan.SizeChanged += (_, _) => LayoutFan(_fanCount);
    }

    public void OnDeviceChanged(InputSource device)
    {
        _device = device;
        MenuButton.Content = HintBar.Caption("Menu", Glyph.Menu, device, icon: "☰");
        EmptyText.Text = $"No games yet. Press {ButtonLabels.Name(device, Glyph.Menu)}, then choose Sync library.";
        HeroHint.Render([new("Browse", Glyph.Confirm)], device);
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

        var items = platforms.Select(p =>
        {
            var req = _svc.Emulators.GetRequirement(p.Slug);
            var emu = req is null ? "No emulator available"
                    : req.Installed ? $"Plays with {req.Emulator.Name}"
                    : $"Needs {req.Emulator.Name} (installs on first play)";
            return new PlatformItem(p, counts.GetValueOrDefault(p.Id), downloaded.GetValueOrDefault(p.Id), emu);
        }).ToList();
        foreach (var item in items) item.PropertyChanged += OnItemChanged;

        _zone = Zone.Platforms;
        _heroItem = null; // force the hero panel to refresh for the new items
        Tiles.ItemsSource = items;
        Tiles.SelectedIndex = items.Count == 0 ? -1 : Math.Clamp(_tileIndex, 0, items.Count - 1);

        var any = items.Count > 0;
        EmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Hero.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

        BuildChips(snap, items, downloaded.Values.Sum());
        BuildRecent(snap?.AllRoms.ToList() ?? new(), platforms);
        _ = LoadIconsAsync(items);
    }

    private void BuildChips(LibrarySnapshot? snap, IReadOnlyList<PlatformItem> items, int downloaded)
    {
        Chips.Children.Clear();
        void Add(string text, bool accent = false) => Chips.Children.Add(new Border
        {
            Style = (Style)FindResource("Chip"),
            Child = new TextBlock { Text = text, FontSize = 15, Foreground = accent ? (Brush)FindResource("Accent") : (Brush)FindResource("Fg") },
        });

        if (snap is null) { Add("Not synced yet"); return; }
        Add($"{items.Count} platforms");
        Add($"{snap.Roms.Count} games");
        var played = snap.Roms.Sum(r => _svc.Stats.TotalMs(snap, r.Id));
        if (played > 0) Add("⏱ " + RommFrontend.Core.Stats.StatsFormat.Duration(played) + " played");
        if (downloaded > 0) Add($"{downloaded} downloaded · {FormatBytes(_svc.Cache.GetCacheSizeBytes())}", accent: true);
        var host = Uri.TryCreate(snap.ServerUrl, UriKind.Absolute, out var u) ? u.Host : snap.ServerUrl;
        Add($"{host}  ·  synced {snap.SyncedAt.LocalDateTime:d MMM HH:mm}");
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1L << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB",
    };

    private void BuildRecent(IReadOnlyList<RommRom> roms, IReadOnlyList<RommPlatform> platforms)
    {
        var byId = roms.ToDictionary(r => r.Id);
        var byPlatform = platforms.ToDictionary(p => p.Id);
        var recent = _svc.History.Recent(14)
            .Where(e => byId.ContainsKey(e.RomId))
            .Select(e => byId[e.RomId])
            .Select(r => new RecentItem(r, byPlatform.GetValueOrDefault(r.PlatformId)))
            .ToList();

        RecentList.ItemsSource = recent;
        RecentList.SelectedIndex = -1;
        RecentSection.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _ = LoadRecentCoversAsync(recent);
    }

    private async Task LoadRecentCoversAsync(IReadOnlyList<RecentItem> items)
    {
        _recentCts?.Cancel();
        _recentCts = new CancellationTokenSource();
        var ct = _recentCts.Token;
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) return;
            try
            {
                var file = await _svc.Cache.GetCoverAsync(item.Rom, ct);
                if (file != null && !ct.IsCancellationRequested) item.Cover = LoadBitmap(file, 264);
            }
            catch (Exception) { /* no cover: the initial placeholder stays */ }
        }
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
                if (file != null) item.Icon = LoadLargestIconFrame(file);
            }
            catch (Exception) { /* a missing icon just leaves the letter placeholder */ }
        }
    }

    /// <summary>.ico files hold several sizes; WPF would otherwise pick the first (often 16px).</summary>
    private static BitmapSource? LoadLargestIconFrame(string path)
    {
        using var fs = System.IO.File.OpenRead(path);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var best = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
        best?.Freeze();
        return best;
    }

    private static BitmapImage LoadBitmap(string path, int decodeWidth)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = decodeWidth;
        bmp.UriSource = new Uri(path);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    // ------------------------------------------------------------------ hero panel

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender == _heroItem && e.PropertyName == nameof(PlatformItem.Icon)) HeroIcon.Source = _heroItem?.Icon;
    }

    private void OnTileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Tiles.SelectedItem is PlatformItem p) ShowHero(p);
    }

    private void ShowHero(PlatformItem p)
    {
        if (ReferenceEquals(p, _heroItem)) return;
        _heroItem = p;

        HeroTitle.Text = p.Title;
        HeroSub.Text = p.Subtitle;
        HeroInitial.Text = p.Initial;
        HeroIcon.Source = p.Icon;
        StatGames.Text = p.GameCount.ToString();
        StatDownloaded.Text = p.Downloaded.ToString();
        StatBios.Text = p.Platform.Firmware.Count.ToString();
        StatGamesLabel.Text = p.GameCount == 1 ? "game" : "games";
        StatBiosLabel.Text = p.Platform.Firmware.Count == 1 ? "BIOS file" : "BIOS files";
        HeroEmu.Text = p.EmulatorText;
        HeroHint.Render([new("Browse", Glyph.Confirm)], _device);

        // Tint the backdrop and the panel with the platform's colour.
        var c = p.AccentColor;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _glow.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x58, c.R, c.G, c.B), TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
        _heroTop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Color.FromArgb(0x95, c.R, c.G, c.B), TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });

        _ = LoadFanAsync(p);
    }

    private void BuildFan()
    {
        for (var i = 0; i < FanSize; i++)
        {
            var picture = new Image { Stretch = Stretch.UniformToFill, Opacity = 0 };
            var label = new TextBlock
            {
                FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Opacity = 0.55,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(10),
            };
            var frame = new Border
            {
                CornerRadius = new CornerRadius(10), Background = Accent.Brush(Color.FromArgb(0x40, 0, 0, 0)),
                ClipToBounds = true, Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.5 },
                Child = new Grid { Children = { label, picture } },
            };
            Fan.Children.Add(frame);
            _fan.Add(new FanSlot { Frame = frame, Picture = picture, Label = label });
        }
    }

    /// <summary>Fans <paramref name="count"/> covers around the centre of the canvas, middle one on top.</summary>
    private void LayoutFan(int count)
    {
        if (Fan.ActualWidth < 10 || Fan.ActualHeight < 10) return;
        var h = Math.Clamp(Fan.ActualHeight * 0.62, 120, 330);
        var w = h * 0.72;
        const double sidePadding = 54; // keeps the tilted outer cards inside the panel
        var step = Math.Min(w * 0.7, (Fan.ActualWidth - 2 * sidePadding - w) / Math.Max(1, count - 1));

        for (var i = 0; i < _fan.Count; i++)
        {
            var slot = _fan[i];
            slot.Frame.Visibility = i < count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= count) continue;

            var offset = i - (count - 1) / 2.0;
            slot.Frame.Width = w;
            slot.Frame.Height = h;
            slot.Frame.RenderTransformOrigin = new Point(0.5, 1);
            slot.Frame.RenderTransform = new RotateTransform(offset * 6);
            Canvas.SetLeft(slot.Frame, Fan.ActualWidth / 2 - w / 2 + offset * step);
            Canvas.SetTop(slot.Frame, (Fan.ActualHeight - h) / 2 + 10 + offset * offset * 4); // centred in the free space
            Panel.SetZIndex(slot.Frame, 100 - (int)Math.Round(Math.Abs(offset) * 10));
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
            _fan[i].Picture.BeginAnimation(OpacityProperty, null);
            _fan[i].Picture.Opacity = 0;
            _fan[i].Picture.Source = null;
            _fan[i].Label.Text = i < picks.Count ? picks[i].Title : "";
        }
        LayoutFan(_fanCount);

        try
        {
            await Task.Delay(140, ct); // skip the work while the player is scrolling quickly
            await Task.WhenAll(picks.Select(async (rom, i) =>
            {
                var file = await _svc.Cache.GetCoverAsync(rom, ct);
                if (file is null || ct.IsCancellationRequested) return;
                _fan[i].Picture.Source = LoadBitmap(file, 340);
                _fan[i].Picture.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            }));
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* covers are decoration; never interrupt browsing for them */ }
    }

    // ------------------------------------------------------------------ navigation

    /// <summary>
    /// Number of tiles per row, measured from real layout: count containers sharing the first one's top edge.
    /// </summary>
    private int Columns()
    {
        if (Tiles.Items.Count == 0) return 1;
        if (Tiles.ItemContainerGenerator.ContainerFromIndex(0) is not FrameworkElement first) return 1;
        var top = first.TranslatePoint(new Point(), Tiles).Y;
        var cols = 0;
        for (var i = 0; i < Tiles.Items.Count; i++)
        {
            if (Tiles.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement c) break;
            if (Math.Abs(c.TranslatePoint(new Point(), Tiles).Y - top) > 1) break;
            cols++;
        }
        return Math.Max(1, cols);
    }

    private void SelectTile(int index)
    {
        Tiles.SelectedIndex = index;
        _tileIndex = index;
        Tiles.ScrollIntoView(Tiles.SelectedItem);
    }

    private void MoveTilesHorizontal(int dir)
    {
        var i = Tiles.SelectedIndex;
        if (i < 0) { if (Tiles.Items.Count > 0) SelectTile(0); return; }
        var next = i + dir;
        if (next >= 0 && next < Tiles.Items.Count) SelectTile(next);
    }

    private void MoveTilesVertical(int dir)
    {
        var count = Tiles.Items.Count;
        var i = Tiles.SelectedIndex;
        if (count == 0) return;
        if (i < 0) { SelectTile(0); return; }

        var cols = Columns();
        var next = i + dir * cols;
        if (next >= 0 && next < count) SelectTile(next);
        else if (dir > 0 && i / cols < (count - 1) / cols) SelectTile(count - 1); // short last row: land on its final tile
        // otherwise at the top/bottom edge: stay put (no wrapping)
    }

    private bool OnTopRow => Tiles.SelectedIndex >= 0 && Tiles.SelectedIndex < Columns();

    private void EnterRecent()
    {
        _tileIndex = Math.Max(0, Tiles.SelectedIndex);
        _zone = Zone.Recent;
        Tiles.SelectedIndex = -1;
        RecentList.SelectedIndex = 0;
        RecentList.ScrollIntoView(RecentList.SelectedItem);
    }

    private void LeaveRecent()
    {
        _zone = Zone.Platforms;
        RecentList.SelectedIndex = -1;
        SelectTile(Math.Clamp(_tileIndex, 0, Math.Max(0, Tiles.Items.Count - 1)));
    }

    private void MoveRecent(int dir)
    {
        var next = Math.Clamp(RecentList.SelectedIndex + dir, 0, RecentList.Items.Count - 1);
        RecentList.SelectedIndex = next;
        RecentList.ScrollIntoView(RecentList.SelectedItem);
    }

    private void Open()
    {
        if (Tiles.SelectedItem is PlatformItem p) _host.Navigate(new GamesView(_svc, _host, p.Platform));
    }

    private async Task PlayRecentAsync(RecentItem item)
    {
        await _host.Play.PlayAsync(item.Rom);
        Reload(); // the game just played moves to the front of the row
    }

    // ------------------------------------------------------------------ mouse

    private void OnTileClick(object sender, MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(Tiles, e.OriginalSource) is PlatformItem item)
        {
            Tiles.SelectedItem = item;
            Open();
            e.Handled = true;
        }
    }

    private void OnRecentClick(object sender, MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(RecentList, e.OriginalSource) is RecentItem item)
        {
            e.Handled = true;
            _ = PlayRecentAsync(item);
        }
    }

    private void OnMenuClick(object sender, RoutedEventArgs e) => _ = _host.ShowMainMenuAsync();

    // ------------------------------------------------------------------ input

    public bool Handle(InputAction action)
    {
        var inRecent = _zone == Zone.Recent;
        switch (action)
        {
            case InputAction.Left: if (inRecent) MoveRecent(-1); else MoveTilesHorizontal(-1); return true;
            case InputAction.Right: if (inRecent) MoveRecent(1); else MoveTilesHorizontal(1); return true;

            case InputAction.Up:
                if (inRecent) return true;
                if (RecentList.Items.Count > 0 && OnTopRow) EnterRecent(); else MoveTilesVertical(-1);
                return true;
            case InputAction.Down:
                if (inRecent) LeaveRecent(); else MoveTilesVertical(1);
                return true;

            case InputAction.PageLeft: if (!inRecent) for (var i = 0; i < 3; i++) MoveTilesVertical(-1); return true;
            case InputAction.PageRight: if (!inRecent) for (var i = 0; i < 3; i++) MoveTilesVertical(1); return true;

            case InputAction.Accept:
                if (inRecent && RecentList.SelectedItem is RecentItem r) _ = PlayRecentAsync(r); else Open();
                return true;

            case InputAction.Options or InputAction.Menu: _ = _host.ShowMainMenuAsync(); return true;
            case InputAction.Back:
                if (inRecent) LeaveRecent(); else _ = _host.ConfirmQuitAsync(); // exiting only asks to exit
                return true;
        }
        return false;
    }
}
