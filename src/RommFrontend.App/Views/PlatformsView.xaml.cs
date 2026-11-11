using RommFrontend.Core;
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

    public RecentItem(RommRom rom, RommPlatform? platform, string? caption = null)
    {
        Rom = rom;
        Caption = caption ?? platform?.Title ?? "";
        AccentBrush = Views.Accent.Brush(Views.Accent.Parse(PlatformStyle.AccentHex(platform?.Slug ?? "", platform?.FamilyName)));
    }

    public RommRom Rom { get; }
    public Brush AccentBrush { get; }
    public string Title => Rom.Title;
    public string Caption { get; }
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";

    public ImageSource? Cover
    {
        get => _cover;
        set { _cover = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Cover))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class PlatformsView : UserControl, IView, IReloadable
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
    private readonly GradientStop _glow;
    private readonly GradientStop _heroTop;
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
        new("Menu", Glyph.Menu),
        new("Home", Glyph.Back),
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

        _heroItem = null; // force the hero panel to refresh for the new items
        Tiles.ItemsSource = items;
        Tiles.SelectedIndex = items.Count == 0 ? -1 : Math.Clamp(_tileIndex, 0, items.Count - 1);

        var any = items.Count > 0;
        EmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Hero.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = any ? Visibility.Visible : Visibility.Collapsed;

        _ = LoadIconsAsync(items);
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

    private void Open()
    {
        if (Tiles.SelectedItem is PlatformItem p) _host.Navigate(new GamesView(_svc, _host, p.Platform));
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

    // ------------------------------------------------------------------ input

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Left: MoveTilesHorizontal(-1); return true;
            case InputAction.Right: MoveTilesHorizontal(1); return true;
            case InputAction.Up:
                if (OnTopRow || Tiles.SelectedIndex < 0) return false;   // up from the first row reaches the tab bar
                MoveTilesVertical(-1);
                return true;
            case InputAction.Down: MoveTilesVertical(1); return true;
            case InputAction.Accept: Open(); return true;
        }
        return false;   // the shoulder buttons, Back and Menu belong to the main window
    }
}
