using RommFrontend.Core.Input;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Api;

namespace RommFrontend.App.Views;

public sealed class PlatformItem(RommPlatform platform, int gameCount, string emulatorText) : INotifyPropertyChanged
{
    private ImageSource? _icon;

    public RommPlatform Platform { get; } = platform;
    public string Title => Platform.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public string CountText => gameCount == 1 ? "1 game" : $"{gameCount} games";
    public string EmulatorText { get; } = emulatorText;
    public int GameCount => gameCount;

    public string Subtitle => string.Join("  ·  ", new[]
    {
        Platform.FamilyName,
        Platform.Generation is > 0 ? $"Gen {Platform.Generation}" : null,
        Platform.Firmware.Count > 0 ? $"{Platform.Firmware.Count} BIOS file(s)" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public ImageSource? Icon
    {
        get => _icon;
        set { _icon = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class PlatformsView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private CancellationTokenSource? _iconCts;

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
    }

    public void OnDeviceChanged(InputSource device)
    {
        var menu = ButtonLabels.Name(device, Glyph.Menu);
        MenuButton.Content = HintBar.Caption("Menu", Glyph.Menu, device, icon: "☰");
        EmptyText.Text = $"No games yet. Press {menu}, then choose Sync library.";
    }

    public void OnShown() => Reload();

    public void Reload()
    {
        var snap = _svc.Library.Current;
        var roms = snap?.Roms ?? new();
        var counts = roms.GroupBy(r => r.PlatformId).ToDictionary(g => g.Key, g => g.Count());
        var items = (snap?.Platforms ?? new()).Select(p =>
        {
            var req = _svc.Emulators.GetRequirement(p.Slug);
            var emu = req is null ? "No emulator available"
                    : req.Installed ? $"Plays with {req.Emulator.Name}"
                    : $"Needs {req.Emulator.Name} (installs on first play)";
            return new PlatformItem(p, counts.GetValueOrDefault(p.Id), emu);
        }).ToList();

        var selected = Tiles.SelectedIndex;
        Tiles.ItemsSource = items;
        Tiles.SelectedIndex = items.Count == 0 ? -1 : Math.Clamp(selected, 0, items.Count - 1);
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SubTitle.Text = snap is null
            ? "Not synced yet"
            : $"{snap.ServerUrl}  ·  synced {snap.SyncedAt.LocalDateTime:g}  ·  {roms.Count} games";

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

    /// <summary>
    /// Number of tiles per row, measured from real layout: count containers sharing the first one's top edge.
    /// Robust against scrollbar width, margins and window size (no hard-coded tile width).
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

    private void Select(int index)
    {
        Tiles.SelectedIndex = index;
        Tiles.ScrollIntoView(Tiles.SelectedItem);
    }

    private void MoveHorizontal(int dir)
    {
        var i = Tiles.SelectedIndex;
        if (i < 0) { if (Tiles.Items.Count > 0) Select(0); return; }
        var next = i + dir;
        if (next >= 0 && next < Tiles.Items.Count) Select(next);
    }

    private void MoveVertical(int dir)
    {
        var count = Tiles.Items.Count;
        var i = Tiles.SelectedIndex;
        if (count == 0) return;
        if (i < 0) { Select(0); return; }

        var cols = Columns();
        var next = i + dir * cols;
        if (next >= 0 && next < count) Select(next);
        else if (dir > 0 && i / cols < (count - 1) / cols) Select(count - 1); // short last row: land on its final tile
        // otherwise at the top/bottom edge: stay put (no wrapping)
    }

    private void Open()
    {
        if (Tiles.SelectedItem is PlatformItem p) _host.Navigate(new GamesView(_svc, _host, p.Platform));
    }

    private void OnTileClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(Tiles, e.OriginalSource) is PlatformItem item)
        {
            Tiles.SelectedItem = item;
            Open();
            e.Handled = true;
        }
    }

    private void OnMenuClick(object sender, RoutedEventArgs e) => _ = _host.ShowMainMenuAsync();

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Left: MoveHorizontal(-1); return true;
            case InputAction.Right: MoveHorizontal(1); return true;
            case InputAction.Up: MoveVertical(-1); return true;
            case InputAction.Down: MoveVertical(1); return true;
            case InputAction.PageLeft: for (var i = 0; i < 3; i++) MoveVertical(-1); return true;
            case InputAction.PageRight: for (var i = 0; i < 3; i++) MoveVertical(1); return true;
            case InputAction.Accept: Open(); return true;
            case InputAction.Options or InputAction.Menu: _ = _host.ShowMainMenuAsync(); return true;
            case InputAction.Back: _ = _host.ConfirmQuitAsync(); return true; // exiting only asks to exit
        }
        return false;
    }
}
