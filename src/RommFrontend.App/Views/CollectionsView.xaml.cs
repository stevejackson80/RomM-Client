using RommFrontend.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;

namespace RommFrontend.App.Views;

/// <summary>One line of the Collections page: a section heading or a collection.</summary>
public sealed class CollectionRow
{
    public string? Heading { get; init; }
    public RommCollection? Collection { get; init; }
    public int Count { get; init; }

    public bool IsHeading => Heading != null;
    public string Name => Collection?.Name ?? "";
    public string CountText => Count == 1 ? "1 game" : $"{Count} games";
    public Visibility HeadingVisibility => IsHeading ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RowVisibility => IsHeading ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>The Collections page: the player's own collections, smart ones and RomM's automatic genres, franchises and so on.</summary>
public partial class CollectionsView : UserControl, IView, IReloadable
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly GradientStop _glow = new(Color.FromArgb(0x40, 0x58, 0xA6, 0xFF), 0);
    private CancellationTokenSource? _heroCts;
    private string? _selectedKey;
    private InputSource _device = InputSource.KeyboardMouse;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Page", Glyph.PageLeft, Glyph.PageRight),
        new("Menu", Glyph.Menu),
        new("Home", Glyph.Back),
    ];

    public CollectionsView(AppServices svc, MainWindow host)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;

        var bg = ((SolidColorBrush)FindResource("Bg")).Color;
        var panel = ((SolidColorBrush)FindResource("Panel")).Color;
        Backdrop.Fill = new RadialGradientBrush
        {
            Center = new Point(0.88, 0.0), GradientOrigin = new Point(0.88, 0.0), RadiusX = 1.05, RadiusY = 1.2,
            GradientStops = { _glow, new GradientStop(Color.FromArgb(0, bg.R, bg.G, bg.B), 1) },
        };
        Hero.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x80, 0x58, 0xA6, 0xFF), 0),
                new GradientStop(panel, 0.6),
                new GradientStop(panel, 1),
            },
        };
    }

    public void OnDeviceChanged(InputSource device)
    {
        _device = device;
        HeroHint.Render([new("Browse", Glyph.Confirm)], device);
        EmptyText.Text = $"No collections yet.\nSync the library ({ButtonLabels.Name(device, Glyph.Menu)} menu) to load them from the server.";
    }

    public void OnShown() => Reload();

    // ------------------------------------------------------------------ data

    private List<CollectionRow> Rows => (List<CollectionRow>)List.ItemsSource;

    public void Reload()
    {
        var snap = _svc.Library.Current;
        var rows = new List<CollectionRow>();
        if (snap != null)
        {
            foreach (var section in LibraryViews.Sections(snap))
            {
                rows.Add(new CollectionRow { Heading = section.Heading });
                rows.AddRange(section.Collections.Select(c => new CollectionRow { Collection = c, Count = LibraryViews.Roms(snap, c).Count }));
            }
        }

        List.ItemsSource = rows;
        var any = rows.Count > 0;
        EmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        List.Visibility = Hero.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        if (!any) return;

        var keep = _selectedKey is null ? -1 : rows.FindIndex(r => r.Collection?.Key == _selectedKey);
        Select(keep >= 0 ? keep : rows.FindIndex(r => !r.IsHeading));
    }

    // ------------------------------------------------------------------ hero panel

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is CollectionRow { Collection: { } c } row) ShowHero(c, row.Count);
    }

    private void ShowHero(RommCollection c, int count)
    {
        _selectedKey = c.Key;
        HeroKind.Text = KindName(c.Kind).ToUpperInvariant();
        HeroTitle.Text = c.Name;
        HeroDescription.Text = c.Description ?? "";
        HeroDescription.Visibility = string.IsNullOrWhiteSpace(c.Description) ? Visibility.Collapsed : Visibility.Visible;

        HeroChips.Children.Clear();
        HeroChips.Children.Add(new Border
        {
            Style = (Style)FindResource("Chip"),
            Child = new TextBlock { Text = count == 1 ? "1 game" : $"{count} games", FontSize = 15 },
        });

        _ = LoadMosaicAsync(c);
    }

    private static string KindName(string kind) => kind switch
    {
        CollectionKind.Mine => "Collection",
        CollectionKind.Smart => "Smart collection",
        CollectionKind.Genre => "Genre",
        CollectionKind.Franchise => "Franchise",
        CollectionKind.Company => "Company",
        CollectionKind.Mode => "Game mode",
        CollectionKind.Series => "Series",
        _ => "Collection",
    };

    private async Task LoadMosaicAsync(RommCollection c)
    {
        _heroCts?.Cancel();
        _heroCts = new CancellationTokenSource();
        var ct = _heroCts.Token;
        Mosaic.Children.Clear();

        var snap = _svc.Library.Current;
        if (snap is null) return;
        var covered = LibraryViews.Roms(snap, c).Where(r => !string.IsNullOrEmpty(r.PathCoverSmall ?? r.UrlCover)).ToList();
        // A spread through the collection rather than its first four titles.
        var picks = covered.Count <= 4 ? covered : Enumerable.Range(0, 4).Select(i => covered[i * covered.Count / 4]).ToList();

        var slots = picks.Select(_ =>
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            var frame = new Border
            {
                Width = 200, Height = 270, CornerRadius = new CornerRadius(10), Margin = new Thickness(6), ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), Child = image,
            };
            Mosaic.Children.Add(frame);
            return image;
        }).ToList();

        try
        {
            await Task.Delay(140, ct);   // skip the work while the player is scrolling quickly
            await Task.WhenAll(picks.Select(async (rom, i) =>
            {
                var file = await _svc.Cache.GetCoverAsync(rom, ct);
                if (file is null || ct.IsCancellationRequested) return;
                slots[i].Source = ImageLoader.Bitmap(file, 400);
            }));
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* covers are decoration; never interrupt browsing for them */ }
    }

    // ------------------------------------------------------------------ navigation

    private void Select(int index)
    {
        if (index < 0 || index >= Rows.Count) return;
        List.SelectedIndex = index;
        // Land on the first collection of a section: show its heading too.
        if (index > 0 && Rows[index - 1].IsHeading) List.ScrollIntoView(Rows[index - 1]);
        List.ScrollIntoView(Rows[index]);
    }

    /// <summary>The next collection in a direction, stepping over section headings; -1 at either end.</summary>
    private int Next(int dir)
    {
        for (var i = List.SelectedIndex + dir; i >= 0 && i < Rows.Count; i += dir)
            if (!Rows[i].IsHeading) return i;
        return -1;
    }

    private void Open()
    {
        if (List.SelectedItem is not CollectionRow { Collection: { } c }) return;
        var snap = _svc.Library.Current;
        if (snap != null) _host.Navigate(new GamesView(_svc, _host, GameListSource.ForCollection(snap, c)));
    }

    private void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (MouseHelpers.ItemAt(List, e.OriginalSource) is CollectionRow { IsHeading: false } row)
        {
            e.Handled = true;
            Select(Rows.IndexOf(row));
            Open();
        }
    }

    public bool Handle(InputAction action)
    {
        if (Rows.Count == 0) return false;
        switch (action)
        {
            case InputAction.Up:
                var up = Next(-1);
                if (up < 0) { List.ScrollIntoView(Rows[0]); return false; }   // the first collection: up reaches the tab bar
                Select(up);
                return true;
            case InputAction.Down:
                var down = Next(1);
                if (down >= 0) Select(down);
                return true;
            case InputAction.Accept: Open(); return true;
        }
        return false;
    }
}
