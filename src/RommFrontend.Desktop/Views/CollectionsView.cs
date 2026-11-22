using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One line of the Collections page: a section heading or a collection.</summary>
public sealed class CollectionRow
{
    public string? Heading { get; init; }
    public RommCollection? Collection { get; init; }
    public int Count { get; init; }

    public bool IsHeading => Heading != null;
    public string Name => Collection?.Name ?? "";
    public string CountText => Count == 1 ? "1 game" : $"{Count} games";
}

/// <summary>The Collections page: the player's own collections, smart ones and RomM's automatic genres, franchises and so on.</summary>
public sealed class CollectionsView : UserControl, IView, IReloadable
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private InputSource _device = InputSource.KeyboardMouse;
    private readonly ListBox _list = new() { Classes = { "plain" }, SelectionMode = SelectionMode.Single };
    private readonly Border _hero = new() { CornerRadius = new CornerRadius(24), Margin = new Thickness(0, 8, 0, 8), ClipToBounds = true, Background = Palette.HeroFill(Palette.AccentColor, 0x80) };
    private readonly TextBlock _heroKind = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Palette.Accent };
    private readonly TextBlock _heroTitle = new() { FontSize = 34, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, MaxHeight = 90, Margin = new Thickness(0, 2, 0, 0), Foreground = Palette.Fg };
    private readonly WrapPanel _heroChips = new() { Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBlock _heroDescription = new() { FontSize = 16, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, MaxHeight = 72, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 14, 0, 0) };
    private readonly UniformGrid _mosaic = new() { Columns = 2, Rows = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxHeight = 440, Margin = new Thickness(0, 18, 0, 0) };
    private readonly HintBar _heroHint = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _emptyText = new() { FontSize = 24, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false, Foreground = Palette.Fg };
    private CancellationTokenSource? _heroCts;
    private string? _selectedKey;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Page", Glyph.PageLeft, Glyph.PageRight),
        new("Home", Glyph.Back),
    ];

    public CollectionsView(AppServices svc, MainWindow host)
    {
        _svc = svc;
        _host = host;

        _list.ItemTemplate = new FuncDataTemplate<CollectionRow>((row, _) => row is null ? new Border() : BuildRow(row), supportsRecycling: false);
        _list.SelectionChanged += OnSelectionChanged;
        _list.AddHandler(PointerReleasedEvent, OnRowClick, RoutingStrategies.Tunnel);

        Grid heroGrid = new() { Margin = new Thickness(30, 28, 30, 22), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        heroGrid.Children.Add(new StackPanel { Children = { _heroKind, _heroTitle, _heroChips } });
        Grid.SetRow(_heroDescription, 1);
        heroGrid.Children.Add(_heroDescription);
        Grid.SetRow(_mosaic, 2);
        heroGrid.Children.Add(_mosaic);
        Grid.SetRow(_heroHint, 3);
        heroGrid.Children.Add(_heroHint);
        _hero.Child = heroGrid;

        Grid columns = new() { ColumnDefinitions = new ColumnDefinitions("*,24,560"), Margin = new Thickness(48, 8, 48, 12) };
        columns.Children.Add(_list);
        Grid.SetColumn(_hero, 2);
        columns.Children.Add(_hero);

        Content = new Grid { Children = { new Border { Background = Palette.Glow(Palette.AccentColor, 0x40), IsHitTestVisible = false }, columns, _emptyText } };
    }

    private static Control BuildRow(CollectionRow row)
    {
        if (row.IsHeading)
            return new TextBlock { Text = row.Heading, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Palette.Muted, Margin = new Thickness(10, 18, 0, 6) };

        Border card = new()
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(14), Margin = new Thickness(6, 4, 26, 4), Padding = new Thickness(20, 14),
            BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Tag = row,
        };
        DockPanel line = new();
        TextBlock count = new() { Text = row.CountText, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted, Margin = new Thickness(16, 0, 0, 0) };
        DockPanel.SetDock(count, Dock.Right);
        line.Children.Add(count);
        line.Children.Add(new TextBlock { Text = row.Name, FontSize = 21, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Fg });
        card.Child = line;

        // The list item's selected state drives the ring.
        card.AttachedToVisualTree += (_, _) =>
        {
            if (card.FindAncestorOfType<ListBoxItem>() is not { } item) return;
            void Apply()
            {
                card.BorderBrush = item.IsSelected ? Palette.Accent : Brushes.Transparent;
                card.Background = item.IsSelected ? Palette.PanelHi : Palette.Panel;
            }
            item.PropertyChanged += (_, e) => { if (e.Property == ListBoxItem.IsSelectedProperty) Apply(); };
            Apply();
        };
        return card;
    }

    public void OnDeviceChanged(InputSource device)
    {
        _heroHint.Render([new("Browse", Glyph.Confirm)], device);
        _device = device;
        _emptyText.Text = EmptyLibraryText.Collections(device, _host.IsSyncing, _svc.Library.Current?.CollectionsProblem);
    }

    public void OnShown() => Reload();

    // ------------------------------------------------------------------ data

    private List<CollectionRow> Rows => (List<CollectionRow>)_list.ItemsSource!;

    public void Reload()
    {
        LibrarySnapshot? snap = _svc.Library.Current;
        List<CollectionRow> rows = new();
        if (snap != null)
        {
            foreach (CollectionSection section in LibraryViews.Sections(snap))
            {
                rows.Add(new CollectionRow { Heading = section.Heading });
                rows.AddRange(section.Collections.Select(c => new CollectionRow { Collection = c, Count = LibraryViews.Roms(snap, c).Count }));
            }
        }

        _list.ItemsSource = rows;
        bool any = rows.Count > 0;
        _emptyText.Text = EmptyLibraryText.Collections(_device, _host.IsSyncing, _svc.Library.Current?.CollectionsProblem);
        _emptyText.IsVisible = !any;
        _list.IsVisible = _hero.IsVisible = any;
        if (!any) return;

        int keep = _selectedKey is null ? -1 : rows.FindIndex(r => r.Collection?.Key == _selectedKey);
        int pick = keep >= 0 ? keep : rows.FindIndex(r => !r.IsHeading);
        Select(pick);
        // The list was just refilled (back at the top): scroll to the selection again once it is laid out.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (pick >= 0 && pick < Rows.Count && _list.SelectedIndex == pick) Select(pick); }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // ------------------------------------------------------------------ hero panel

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_list.SelectedItem is CollectionRow { Collection: { } c } row) ShowHero(c, row.Count);
    }

    private void ShowHero(RommCollection c, int count)
    {
        _selectedKey = c.Key;
        _heroKind.Text = KindName(c.Kind).ToUpperInvariant();
        _heroTitle.Text = c.Name;
        _heroDescription.Text = c.Description ?? "";
        _heroDescription.IsVisible = !string.IsNullOrWhiteSpace(c.Description);

        _heroChips.Children.Clear();
        _heroChips.Children.Add(Palette.Chip(count == 1 ? "1 game" : $"{count} games", 15, null, Palette.Hex("#33000000")));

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
        CancellationToken ct = _heroCts.Token;
        _mosaic.Children.Clear();

        LibrarySnapshot? snap = _svc.Library.Current;
        if (snap is null) return;
        List<RommRom> covered = LibraryViews.Roms(snap, c).Where(r => !string.IsNullOrEmpty(r.PathCoverSmall ?? r.UrlCover)).ToList();
        // A spread through the collection rather than its first four titles.
        List<RommRom> picks = covered.Count <= 4 ? covered : Enumerable.Range(0, 4).Select(i => covered[i * covered.Count / 4]).ToList();

        List<Image> slots = picks.Select(_ =>
        {
            Image image = new() { Stretch = Stretch.UniformToFill };
            _mosaic.Children.Add(new Border
            {
                Width = 200, Height = 270, CornerRadius = new CornerRadius(10), Margin = new Thickness(6), ClipToBounds = true,
                Background = Palette.Hex("#40000000"), Child = image,
            });
            return image;
        }).ToList();

        try
        {
            await Task.Delay(140, ct);   // skip the work while the player is scrolling quickly
            await Task.WhenAll(picks.Select(async (rom, i) =>
            {
                string? file = await _svc.Cache.GetCoverAsync(rom, ct);
                if (file is null || ct.IsCancellationRequested) return;
                if (Images.Load(file, 400) is { } bmp) slots[i].Source = bmp;
            }));
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* covers are decoration; never interrupt browsing for them */ }
    }

    // ------------------------------------------------------------------ navigation

    private void Select(int index)
    {
        if (index < 0 || index >= Rows.Count) return;
        _list.SelectedIndex = index;
        // Land on the first collection of a section: show its heading too.
        if (index > 0 && Rows[index - 1].IsHeading) _list.ScrollIntoView(Rows[index - 1]);
        _list.ScrollIntoView(Rows[index]);
    }

    /// <summary>The next collection in a direction, stepping over section headings; -1 at either end.</summary>
    private int Next(int dir)
    {
        for (int i = _list.SelectedIndex + dir; i >= 0 && i < Rows.Count; i += dir)
            if (!Rows[i].IsHeading) return i;
        return -1;
    }

    private void Open()
    {
        if (_list.SelectedItem is not CollectionRow { Collection: { } c }) return;
        LibrarySnapshot? snap = _svc.Library.Current;
        if (snap != null) _host.Navigate(new GamesView(_svc, _host, GameListSource.ForCollection(snap, c)));
    }

    private void OnRowClick(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        for (Visual? v = e.Source as Visual; v != null; v = v.GetVisualParent())
        {
            if (v is ListBoxItem { DataContext: CollectionRow { IsHeading: false } row })
            {
                e.Handled = true;
                Select(Rows.IndexOf(row));
                Open();
                return;
            }
        }
    }

    public bool Handle(InputAction action)
    {
        if (_list.ItemsSource is not List<CollectionRow> { Count: > 0 }) return false;
        switch (action)
        {
            case InputAction.Up:
                int up = Next(-1);
                if (up < 0) { _list.ScrollIntoView(Rows[0]); return false; }   // the first collection: up reaches the tab bar
                Select(up);
                return true;
            case InputAction.Down:
                int down = Next(1);
                if (down >= 0) Select(down);
                return true;
            case InputAction.Accept: Open(); return true;
        }
        return false;
    }
}
