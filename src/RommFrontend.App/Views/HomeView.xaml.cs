using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;

namespace RommFrontend.App.Views;

/// <summary>The Home page: library totals, then rows of games to carry on with, try next, or that were just added.</summary>
public partial class HomeView : UserControl, IView, IReloadable
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly List<ListBox> _rows;
    private CancellationTokenSource? _coverCts;
    private int _row, _col;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Page", Glyph.PageLeft, Glyph.PageRight),
        new("Menu", Glyph.Menu),
        new("Quit", Glyph.Back),
    ];

    public HomeView(AppServices svc, MainWindow host)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;
        _rows = [RecentList, RecommendedList, AddedList];
    }

    public void OnDeviceChanged(InputSource device) =>
        EmptyText.Text = $"No games yet. Press {ButtonLabels.Name(device, Glyph.Menu)}, then choose Sync library.";

    public void OnShown() => Reload();

    private List<ListBox> Visible => _rows.Where(r => r.Items.Count > 0).ToList();

    // ------------------------------------------------------------------ data

    public void Reload()
    {
        var snap = _svc.Library.Current;
        var byId = (snap?.AllRoms ?? Enumerable.Empty<RommRom>()).GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        var platforms = (snap?.Platforms ?? new()).ToDictionary(p => p.Id);
        RommPlatform? PlatformOf(RommRom r) => platforms.GetValueOrDefault(r.PlatformId);

        var recent = _svc.History.Recent(14)
            .Where(e => byId.ContainsKey(e.RomId))
            .Select(e => byId[e.RomId])
            .Select(r => new RecentItem(r, PlatformOf(r)))
            .ToList();

        var recommended = snap is null ? new() : LibraryViews.Recommended(snap, 20)
            .Select(x => new RecentItem(x.Rom, PlatformOf(x.Rom), Why(x.Recommendation, PlatformOf(x.Rom))))
            .ToList();

        var added = snap is null ? new() : LibraryViews.RecentlyAdded(snap, 20)
            .Select(r => new RecentItem(r, PlatformOf(r)))
            .ToList();

        Fill(RecentList, RecentSection, recent);
        Fill(RecommendedList, RecommendedSection, recommended);
        Fill(AddedList, AddedSection, added);

        BuildStats(snap);
        EmptyText.Visibility = snap is null || snap.Roms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = EmptyText.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

        Select(_row, _col);
        _ = LoadCoversAsync(recent.Concat(recommended).Concat(added).ToList());
    }

    private static string Why(RommRecommendation rec, RommPlatform? platform) =>
        rec.Why.Length > 0 ? rec.Why : platform?.Title ?? "";

    private static void Fill(ListBox list, FrameworkElement section, List<RecentItem> items)
    {
        list.ItemsSource = items;
        list.SelectedIndex = -1;
        section.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildStats(LibrarySnapshot? snap)
    {
        StatTiles.Children.Clear();
        if (snap is null) return;

        var played = snap.Roms.Sum(r => _svc.Stats.TotalMs(snap, r.Id));
        var downloaded = snap.Roms.Count(r => _svc.Cache.IsRomCached(r));
        var stats = snap.Stats;

        Tile((stats?.Roms ?? snap.Roms.Count).ToString("N0"), "games");
        Tile((stats?.Platforms ?? snap.Platforms.Count).ToString("N0"), "platforms");
        if (stats is { TotalFilesizeBytes: > 0 }) Tile(Format.Bytes(stats.TotalFilesizeBytes), "library size");
        if (stats is { Saves: > 0 }) Tile(stats.Saves.ToString("N0"), "saves");
        if (stats is { States: > 0 }) Tile(stats.States.ToString("N0"), "save states");
        if (played > 0) Tile(StatsFormat.Duration(played), "played");
        if (downloaded > 0) Tile(downloaded.ToString("N0"), "downloaded", accent: true);
    }

    private void Tile(string value, string label, bool accent = false)
    {
        StatTiles.Children.Add(new Border
        {
            Background = (System.Windows.Media.Brush)FindResource("Panel"), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20, 12, 20, 12), Margin = new Thickness(8, 0, 4, 8), MinWidth = 120,
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = value, FontSize = 30, FontWeight = FontWeights.Bold,
                        Foreground = (System.Windows.Media.Brush)FindResource(accent ? "Accent" : "Fg"),
                    },
                    new TextBlock { Text = label, FontSize = 14, Foreground = (System.Windows.Media.Brush)FindResource("Muted") },
                },
            },
        });
    }

    private async Task LoadCoversAsync(List<RecentItem> items)
    {
        _coverCts?.Cancel();
        _coverCts = new CancellationTokenSource();
        var ct = _coverCts.Token;
        foreach (var item in items)
        {
            if (ct.IsCancellationRequested) return;
            if (item.Cover != null) continue;
            try
            {
                var file = await _svc.Cache.GetCoverAsync(item.Rom, ct);
                if (file != null && !ct.IsCancellationRequested) item.Cover = ImageLoader.Bitmap(file, 330);
            }
            catch (Exception) { /* no cover: the initial placeholder stays */ }
        }
    }

    // ------------------------------------------------------------------ navigation

    private void Select(int row, int col)
    {
        var visible = Visible;
        if (visible.Count == 0) return;
        _row = Math.Clamp(row, 0, visible.Count - 1);
        var list = visible[_row];
        _col = Math.Clamp(col, 0, list.Items.Count - 1);
        foreach (var other in _rows.Where(r => r != list)) other.SelectedIndex = -1;
        list.SelectedIndex = _col;
        list.ScrollIntoView(list.SelectedItem);
        (list.Parent as FrameworkElement)?.BringIntoView();
        if (_row == 0) Scroller.ScrollToTop();   // the totals sit above the first row
    }

    private async Task ActivateAsync(ListBox list, RecentItem item)
    {
        if (list == RecentList)
        {
            await _host.Play.PlayAsync(item.Rom);
            Reload();   // the game just played moves to the front of the row
            return;
        }

        var snap = _svc.Library.Current;
        var platform = snap?.Platforms.FirstOrDefault(p => p.Id == item.Rom.PlatformId);
        if (platform is null) return;
        _host.Navigate(new GamesView(_svc, _host, GameListSource.ForPlatform(snap, platform, item.Rom.Id)));
    }

    private void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox list && MouseHelpers.ItemAt(list, e.OriginalSource) is RecentItem item)
        {
            e.Handled = true;
            var visible = Visible;
            Select(visible.IndexOf(list), list.Items.IndexOf(item));
            _ = ActivateAsync(list, item);
        }
    }

    public bool Handle(InputAction action)
    {
        var visible = Visible;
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
                if (visible[_row].SelectedItem is RecentItem item) _ = ActivateAsync(visible[_row], item);
                return true;
        }
        return false;
    }
}
