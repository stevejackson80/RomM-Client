using RommFrontend.Core;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.Core.Api;
using RommFrontend.Core.Audio;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;

namespace RommFrontend.App.Views;

/// <summary>One row in the games list. Thumbnail and downloaded state update the row live.</summary>
public sealed class GameItem : INotifyPropertyChanged
{
    private bool _cached;
    private ImageSource? _thumb;

    private string _played = "";

    public GameItem(RommRom rom, bool cached, Brush accent, string? platformName = null)
    {
        Rom = rom;
        _cached = cached;
        AccentBrush = accent;
        PlatformName = platformName;
    }

    /// <summary>Shown in the row when the list mixes platforms (collections, search).</summary>
    public string? PlatformName { get; }

    /// <summary>Playtime and status for the row ("2h 05m · Finished"); empty for a game you haven't touched.</summary>
    public string Played
    {
        get => _played;
        set { if (_played == value) return; _played = value; Raise(nameof(Played)); Raise(nameof(Meta)); }
    }

    public RommRom Rom { get; }
    public Brush AccentBrush { get; }
    public string Title => Rom.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public bool HasSoundtrack => Rom.HasSoundtrack || RomFiles.Soundtrack(Rom).Count > 0;

    public Visibility SoundtrackVisibility => HasSoundtrack ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DownloadedVisibility => Cached ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Second line of the row: regions and size.</summary>
    public string Meta => string.Join("  ·  ", new[]
    {
        PlatformName,
        Rom.Regions.Count > 0 ? string.Join(", ", Rom.Regions) : null,
        Format.Bytes(RomFiles.GameSizeBytes(Rom)),
        Rom.AlternateVersions.Count > 0 ? $"{Rom.AlternateVersions.Count + 1} versions" : null,
        Played,
    }.Where(s => !string.IsNullOrEmpty(s)));

    public bool Cached
    {
        get => _cached;
        set
        {
            if (_cached == value) return;
            _cached = value;
            Raise(nameof(Cached));
            Raise(nameof(DownloadedVisibility));
        }
    }

    public ImageSource? Thumb
    {
        get => _thumb;
        set { _thumb = value; Raise(nameof(Thumb)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}

internal static class Format
{
    public static string Bytes(long bytes) => bytes switch
    {
        <= 0 => "",
        < 1L << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB",
    };

    public static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    /// <summary>Black or white text, whichever reads better on the given accent.</summary>
    public static Brush TextOn(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 150 ? Brushes.Black : Brushes.White;
}

internal static class ImageLoader
{
    public static BitmapImage Bitmap(string path, int decodeWidth)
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

    /// <summary>.ico files hold several sizes; WPF would otherwise pick the first (often 16px).</summary>
    public static BitmapSource? LargestIconFrame(string path)
    {
        using var fs = System.IO.File.OpenRead(path);
        var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var best = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
        best?.Freeze();
        return best;
    }
}

public partial class GamesView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly GameListSource _source;
    private readonly List<GameItem> _all;
    private readonly Color _accent;
    private readonly SemaphoreSlim _thumbGate = new(3); // don't open dozens of cover downloads at once
    private CancellationTokenSource? _coverCts;
    private InputSource _device = InputSource.KeyboardMouse;

    public IReadOnlyList<Hint> Hints { get; }

    private bool IsTopLevel => _source.IsSearchPage;

    public GamesView(AppServices svc, MainWindow host, RommPlatform platform)
        : this(svc, host, GameListSource.ForPlatform(svc.Library.Current, platform)) { }

    public GamesView(AppServices svc, MainWindow host, GameListSource source)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;
        _source = source;
        _accent = Accent.Parse(source.AccentHex);
        var accentBrush = Accent.Brush(_accent);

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
        var platforms = (svc.Library.Current?.Platforms ?? new()).ToDictionary(p => p.Id);
        var brushes = new Dictionary<int, Brush>();
        GameItem Make(RommRom r)
        {
            if (!source.MixedPlatforms) return new GameItem(r, svc.Cache.IsRomCached(r), accentBrush);
            if (!platforms.TryGetValue(r.PlatformId, out var p)) return new GameItem(r, svc.Cache.IsRomCached(r), accentBrush);
            if (!brushes.TryGetValue(p.Id, out var b)) brushes[p.Id] = b = Accent.Brush(Accent.Parse(PlatformStyle.AccentHex(p.Slug, p.FamilyName)));
            return new GameItem(r, svc.Cache.IsRomCached(r), b, p.Title);
        }

        _all = source.Roms
            .OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .Select(Make)
            .ToList();

        foreach (var g in _all) g.Played = PlayedText(g.Rom);

        Title.Text = source.Title;
        if (source.Glyph != null)
        {
            PlatformInitial.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            PlatformInitial.Text = source.Glyph;
            PlatformInitial.Opacity = 0.9;
        }
        else PlatformInitial.Text = source.Title.Length > 0 ? source.Title[..1].ToUpperInvariant() : "?";
        if (IsTopLevel) BackButton.Visibility = Visibility.Collapsed;
        StyleForPlatform();
        UpdateChips();
        ApplyFilter("");
        if (source.SelectRomId is { } want && _all.FirstOrDefault(g => g.Rom.Id == want) is { } pick)
        {
            List.SelectedItem = pick;
            Loaded += (_, _) => List.ScrollIntoView(pick);
        }
        _ = LoadPlatformIconAsync();

        // The soundtrack card follows the global player; unsubscribe when this screen goes away.
        host.Soundtrack.Changed += OnSoundtrackChanged;
        svc.StatsChanged += OnStatsChanged;
        Unloaded += (_, _) =>
        {
            host.Soundtrack.Changed -= OnSoundtrackChanged;
            svc.StatsChanged -= OnStatsChanged;
            _autoplayCts?.Cancel();
            if (host.Soundtrack.IsActive) host.Soundtrack.Stop(); // no game is selected any more
        };
    }

    // ------------------------------------------------------------------ look

    private void StyleForPlatform()
    {
        var bg = ((SolidColorBrush)FindResource("Bg")).Color;
        var panel = ((SolidColorBrush)FindResource("Panel")).Color;
        Backdrop.Fill = new RadialGradientBrush
        {
            Center = new Point(0.88, 0.0), GradientOrigin = new Point(0.88, 0.0), RadiusX = 1.05, RadiusY = 1.2,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x58, _accent.R, _accent.G, _accent.B), 0),
                new GradientStop(Color.FromArgb(0, bg.R, bg.G, bg.B), 1),
            },
        };
        Hero.Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x90, _accent.R, _accent.G, _accent.B), 0),
                new GradientStop(panel, 0.6),
                new GradientStop(panel, 1),
            },
        };
        PlayButton.Background = Accent.Brush(_accent);
        LogoBacking.Background = Accent.Brush(Color.FromArgb(0xD0, _accent.R, _accent.G, _accent.B)); // keeps dark logos readable
    }

    private async Task LoadPlatformIconAsync()
    {
        if (_source.Platform is not { } platform) return;
        try
        {
            var file = await _svc.Cache.GetPlatformIconAsync(platform);
            if (file != null) PlatformIcon.Source = ImageLoader.LargestIconFrame(file);
        }
        catch (Exception) { /* the letter placeholder stays */ }
    }

    private void UpdateChips()
    {
        Chips.Children.Clear();
        void Add(string text, bool accent = false) => Chips.Children.Add(new Border
        {
            Style = (Style)FindResource("Chip"),
            Child = new TextBlock { Text = text, FontSize = 15, Foreground = accent ? new SolidColorBrush(_accent) : (Brush)FindResource("Fg") },
        });

        Add(_all.Count == 1 ? "1 game" : $"{_all.Count} games");
        var downloaded = _all.Count(g => g.Cached);
        if (downloaded > 0) Add($"{downloaded} downloaded", accent: true);
        var sound = _all.Count(g => g.HasSoundtrack);
        if (sound > 0) Add($"♪ {sound} with soundtrack");
    }

    public void OnDeviceChanged(InputSource device)
    {
        _device = device;
        BackButton.Content = HintBar.Caption("Back", Glyph.Back, device, icon: "←");
        PlayButton.Content = HintBar.Caption("Play", Glyph.Confirm, device, icon: "▶", fontSize: 24, foreground: Format.TextOn(_accent));
        SearchPlaceholder.Children.Clear();
        SearchPlaceholder.Children.Add(new TextBlock { Text = "Search games…", FontSize = 20, Foreground = (Brush)FindResource("Muted"), VerticalAlignment = VerticalAlignment.Center });
        var searchGlyph = HintBar.ButtonVisual(device, Glyph.Search);
        searchGlyph.Margin = new Thickness(12, 0, 0, 0);
        SearchPlaceholder.Children.Add(searchGlyph);
        UpdateSoundCard();
    }

    public void OnShown()
    {
        foreach (var g in _all) g.Cached = _svc.Cache.IsRomCached(g.Rom);
        UpdateChips();
        var i = List.SelectedIndex;
        ApplyFilter(SearchBox.Text, keepSelection: true);
        if (i >= 0 && i < List.Items.Count) List.SelectedIndex = i;
        // On the Search page a keyboard user should be able to just start typing.
        if (IsTopLevel && !_host.UsingController && !SearchBox.IsKeyboardFocused)
            Dispatcher.BeginInvoke(new Action(ShowSearch), System.Windows.Threading.DispatcherPriority.Input);
    }

    // ------------------------------------------------------------------ list & filtering

    private void ApplyFilter(string text, bool keepSelection = false)
    {
        var q = text.Trim();
        var items = q.Length == 0 ? _all : _all.Where(g => GameSearch.Rank(g.Title, q) >= 0).ToList();
        List.ItemsSource = items;
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = q.Length == 0 ? "No games." : $"No games match “{q}”.";
        if (!keepSelection) List.SelectedIndex = items.Count > 0 ? 0 : -1;
    }

    private GameItem? Selected => List.SelectedItem as GameItem;

    private void OnRowLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: GameItem { Thumb: null } g }) _ = LoadThumbAsync(g);
    }

    private async Task LoadThumbAsync(GameItem g)
    {
        await _thumbGate.WaitAsync();
        try
        {
            var file = await _svc.Cache.GetCoverAsync(g.Rom);
            if (file != null) g.Thumb = ImageLoader.Bitmap(file, 120);
        }
        catch (Exception) { /* no cover: the initial placeholder stays */ }
        finally { _thumbGate.Release(); }
    }

    // ------------------------------------------------------------------ search & suggestions

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter(SearchBox.Text);
        UpdateDropdown();
    }

    private IReadOnlyList<Suggestion> Suggest(string text) =>
        GameSearch.Best(_all, g => g.Title, text, 8)
            .Select(g => new Suggestion(g.Title, g.Rom.Regions.Count > 0 ? string.Join(", ", g.Rom.Regions) : Format.Bytes(RomFiles.GameSizeBytes(g.Rom)), g))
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
            Title = _source.IsSearchPage ? "Search all games" : $"Search {_source.Title}",
            Initial = SearchBox.Text,
            Suggest = Suggest,
            TextChanged = text => SearchBox.Text = text, // the list behind filters live as you type
        });
        if (result.Picked != null) PickSuggestion(result.Picked);
        ApplyAutoplay(); // autoplay waits while the keyboard is open; pick it up again now
    }

    // ------------------------------------------------------------------ detail panel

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
            Cover.Source = null;
            DetailTitle.Text = DetailSummary.Text = "";
            DetailChips.Children.Clear();
            StatsCard.Visibility = Visibility.Collapsed;
            SoundCard.Visibility = Visibility.Collapsed;
            ApplyAutoplay(); // nothing selected: the music stops
            return;
        }

        var rom = g.Rom;
        DetailTitle.Text = rom.Title;
        DetailSummary.Text = rom.Summary ?? "";
        UpdateDetailChips(g);
        ApplyAutoplay(); // stop the previous game's music now; start this one's once the selection settles
        UpdateSoundCard();
        Cover.Source = null;

        try
        {
            await Task.Delay(120, ct); // don't fetch covers while the player is scrolling quickly
            var file = await _svc.Cache.GetCoverAsync(rom, ct);
            if (file is null || ct.IsCancellationRequested) return;
            Cover.Source = ImageLoader.Bitmap(file, 700);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* bad/missing cover art is not worth interrupting for */ }
    }

    private void UpdateDetailChips(GameItem g)
    {
        DetailChips.Children.Clear();
        void Add(string text, bool accent = false) => DetailChips.Children.Add(new Border
        {
            Style = (Style)FindResource("Chip"),
            Background = (Brush)FindResource("PanelHi"),
            Child = new TextBlock { Text = text, FontSize = 14, Foreground = accent ? new SolidColorBrush(_accent) : (Brush)FindResource("Fg") },
        });

        foreach (var region in g.Rom.Regions) Add(region);
        if (Format.Bytes(RomFiles.GameSizeBytes(g.Rom)) is { Length: > 0 } size) Add(size);
        if (g.Rom.AlternateVersions.Count > 0) Add($"{g.Rom.AlternateVersions.Count + 1} versions");
        Add(g.Cached ? "✓ Downloaded" : "Streams on play", accent: g.Cached);
        UpdateStatsPanel(g);
    }

    // ------------------------------------------------------------------ server stats

    private long PlaytimeMs(RommRom rom) => _svc.Stats.TotalMs(_svc.Library.Current, rom.Id);

    /// <summary>Row text: total time played and your status on the server.</summary>
    private string PlayedText(RommRom rom)
    {
        var parts = new List<string>();
        if (PlaytimeMs(rom) is > 0 and var ms) parts.Add("⏱ " + StatsFormat.Duration(ms));
        if (rom.RomUser?.Status is { Length: > 0 } st) parts.Add(RomStatus.Display(st));
        if (rom.RomUser is { Backlogged: true }) parts.Add("Backlog");
        return string.Join("  ·  ", parts);
    }

    private void OnStatsChanged() => Dispatcher.BeginInvoke(() =>
    {
        foreach (var g in _all) g.Played = PlayedText(g.Rom);
        if (Selected is { } sel) UpdateStatsPanel(sel);
    });

    /// <summary>The "Your progress" card under the cover: playtime, last played, status, completion and rating.</summary>
    private void UpdateStatsPanel(GameItem g)
    {
        var rom = g.Rom;
        var user = rom.RomUser;
        StatsRows.Children.Clear();
        void Row(string label, string value, bool accent = false)
        {
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock { Text = label, FontSize = 15, Foreground = (Brush)FindResource("Muted") });
            var v = new TextBlock { Text = value, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = accent ? new SolidColorBrush(_accent) : (Brush)FindResource("Fg") };
            Grid.SetColumn(v, 1);
            grid.Children.Add(v);
            StatsRows.Children.Add(grid);
        }

        var ms = PlaytimeMs(rom);
        Row("Time played", StatsFormat.Duration(ms), accent: ms > 0);
        Row("Last played", StatsFormat.Ago(user?.LastPlayed, DateTimeOffset.Now));
        Row("Status", RomStatus.Display(user?.Status), accent: user?.Status is RomStatus.Finished or RomStatus.Completed100);
        if (user is { Completion: > 0 })
        {
            Row("Completion", $"{user.Completion}%");
            StatsRows.Children.Add(new ProgressBar { Minimum = 0, Maximum = 100, Value = user.Completion, Height = 6, Margin = new Thickness(0, 2, 0, 4),
                Foreground = new SolidColorBrush(_accent), Background = (Brush)FindResource("PanelHi"), BorderThickness = new Thickness(0) });
        }
        Row("Rating", StatsFormat.Rating(user?.Rating ?? 0));
        if (user is { Difficulty: > 0 }) Row("Difficulty", $"{user.Difficulty}/10");
        if (user is { Backlogged: true }) Row("Backlog", "Yes");
        StatsCard.Visibility = Visibility.Visible;
    }

    /// <summary>Edit status, completion, rating, difficulty and flags; each change is saved to the server straight away.</summary>
    private async Task EditProgressAsync(GameItem g)
    {
        var rom = g.Rom;
        const string Tick = "";
        while (true)
        {
            var u = rom.RomUser ?? new RommRomUser { Id = -1 };
            var entries = new List<MenuEntry>
            {
                new("", "Status", RomStatus.Display(u.Status)),
                new("", "Completion", $"{u.Completion}%"),
                new("", "Rating", StatsFormat.Rating(u.Rating)),
                new("", "Difficulty", u.Difficulty > 0 ? $"{u.Difficulty}/10" : "Not set"),
                new("", "Backlog", u.Backlogged ? "On" : "Off"),
                new("", "Now playing", u.NowPlaying ? "On" : "Off"),
            };
            var pick = await _host.ShowMenuAsync("Your progress", entries, g.Title + " · saved to your RomM server");
            if (pick < 0) return;

            var w = new RomUserWrite
            {
                IsMainSibling = u.IsMainSibling, Backlogged = u.Backlogged, NowPlaying = u.NowPlaying, Hidden = u.Hidden,
                Rating = u.Rating, Difficulty = u.Difficulty, Completion = u.Completion, Status = u.Status,
            };
            switch (pick)
            {
                case 0:
                {
                    var choices = RomStatus.All.Select(x => new MenuEntry(x == u.Status ? Tick : "", RomStatus.Display(x))).ToList();
                    choices.Add(new MenuEntry("", "Clear status"));
                    var c = await _host.ShowMenuAsync("Status", choices, null);
                    if (c < 0) continue;
                    w.Status = c < RomStatus.All.Count ? RomStatus.All[c] : null;
                    if (w.Status == RomStatus.Completed100) w.Completion = 100;
                    break;
                }
                case 1:
                {
                    var steps = new[] { 0, 10, 25, 50, 75, 90, 100 };
                    var c = await _host.ShowMenuAsync("Completion", steps.Select(x => new MenuEntry(x == u.Completion ? Tick : "", $"{x}%")).ToList(), null);
                    if (c < 0) continue;
                    w.Completion = steps[c];
                    break;
                }
                case 2:
                case 3:
                {
                    var current = pick == 2 ? u.Rating : u.Difficulty;
                    var c = await _host.ShowMenuAsync(pick == 2 ? "Rating" : "Difficulty",
                        Enumerable.Range(0, 11).Select(x => new MenuEntry(x == current ? Tick : "", x == 0 ? "Not set" : $"{x} / 10")).ToList(), null);
                    if (c < 0) continue;
                    if (pick == 2) w.Rating = c; else w.Difficulty = c;
                    break;
                }
                case 4: w.Backlogged = !u.Backlogged; break;
                case 5: w.NowPlaying = !u.NowPlaying; break;
            }

            try
            {
                var client = _svc.Client ?? throw new InvalidOperationException("Not connected to your server.");
                var saved = await client.UpdateRomPropsAsync(rom.Id, w, updateLastPlayed: false);
                await _svc.Library.ApplyRomUserAsync(rom.Id, saved ?? ToRecord(w, u));
                _svc.NotifyStatsChanged();
            }
            catch (Exception ex)
            {
                await _host.ChoiceAsync("Couldn't save to your server", ex.Message, "OK");
            }
        }
    }

    private static RommRomUser ToRecord(RomUserWrite w, RommRomUser old) => new()
    {
        Id = old.Id, LastPlayed = old.LastPlayed, IsMainSibling = w.IsMainSibling, Backlogged = w.Backlogged, NowPlaying = w.NowPlaying,
        Hidden = w.Hidden, Rating = w.Rating, Difficulty = w.Difficulty, Completion = w.Completion, Status = w.Status,
    };

    // ------------------------------------------------------------------ soundtrack

    private void OnSoundtrackChanged() => UpdateSoundCard();

    // ---------- autoplay: the music follows the selected game ----------

    private CancellationTokenSource? _autoplayCts;
    private int _autoplayStoppedFor = -1; // a game whose music the player stopped on purpose: don't restart it

    /// <summary>
    /// Call whenever the selection changes (or a dialog closes). Moving to another game stops the old game's music
    /// at once; a game with a soundtrack starts playing once it has stayed selected for a moment.
    /// </summary>
    private void ApplyAutoplay()
    {
        _autoplayCts?.Cancel();
        var player = _host.Soundtrack;
        var g = Selected;

        if (SoundtrackAutoplay.ShouldStop(player.IsActive, player.Rom?.Id, g?.Rom.Id)) player.Stop();
        if (g is null) return;
        if (_autoplayStoppedFor != -1 && _autoplayStoppedFor != g.Rom.Id) _autoplayStoppedFor = -1; // moved on: forget it

        if (!SoundtrackAutoplay.ShouldStart(_svc.Settings.AutoplaySoundtrack, g.HasSoundtrack,
                stoppedByUser: _autoplayStoppedFor == g.Rom.Id, alreadyPlaying: player.IsFor(g.Rom))) return;

        var cts = _autoplayCts = new CancellationTokenSource();
        _ = StartAutoplayAfterSettlingAsync(g, cts.Token);
    }

    private async Task StartAutoplayAfterSettlingAsync(GameItem g, CancellationToken ct)
    {
        try { await Task.Delay(SoundtrackAutoplay.Settle, ct); }
        catch (OperationCanceledException) { return; }

        // Still the selected game, and nothing (menu, keyboard, message) is open on top of it?
        if (Selected != g || _host.HasDialogOpen || ct.IsCancellationRequested) return;
        if (!await EnsureFilesAsync(g.Rom, quiet: true) || Selected != g || ct.IsCancellationRequested) return;
        _host.Soundtrack.Play(g.Rom);
    }

    /// <summary>The card shows the soundtrack of the selected game and drives the global player.</summary>
    private void UpdateSoundCard()
    {
        if (Selected is not { HasSoundtrack: true } g) { SoundCard.Visibility = Visibility.Collapsed; return; }

        var rom = g.Rom;
        var tracks = RomFiles.Soundtrack(rom);
        var player = _host.Soundtrack;
        var mine = player.IsFor(rom);
        SoundCard.Visibility = Visibility.Visible;
        SoundIcon.Foreground = new SolidColorBrush(_accent);

        SoundTitle.Text = tracks.Count switch
        {
            0 => "Soundtrack",
            1 => System.IO.Path.GetFileNameWithoutExtension(tracks[0].FileName),
            _ => $"Soundtrack · {tracks.Count} tracks",
        };

        var size = tracks.Sum(t => t.FileSizeBytes);
        var saved = tracks.Count > 0 && tracks.All(t => _svc.Cache.IsAudioCached(rom, t));
        var baseInfo = string.Join("  ·  ", new[] { Format.Bytes(size), saved ? "Saved for offline" : "Streams from your server" }.Where(s => s.Length > 0));

        if (mine && player.State != SoundtrackState.Stopped)
        {
            SoundInfo.Text = player.Duration > TimeSpan.Zero
                ? $"{Format.Time(player.Position)} / {Format.Time(player.Duration)}  ·  {player.Source}"
                : $"{player.Source}…";
            SoundProgress.Visibility = player.Duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
            SoundProgress.Value = player.Duration > TimeSpan.Zero ? Math.Clamp(player.Position.TotalSeconds / player.Duration.TotalSeconds, 0, 1) : 0;
            SoundProgress.Foreground = new SolidColorBrush(_accent);
        }
        else
        {
            SoundInfo.Text = player.Error is { } err && !mine ? baseInfo : (mine && player.Error is { } e2 ? e2 : baseInfo);
            SoundProgress.Visibility = Visibility.Collapsed;
        }

        var (label, icon) = !mine || player.State == SoundtrackState.Stopped ? ("Play", "▶")
            : player.State == SoundtrackState.Playing ? ("Pause", "⏸")
            : player.State == SoundtrackState.Paused ? ("Resume", "▶")
            : ("Loading…", "♪");
        SoundButton.Content = HintBar.Caption(label, Glyph.Soundtrack, _device, icon: icon, fontSize: 17);
        SoundIcon.Text = mine && player.State == SoundtrackState.Playing ? "" : ""; // volume vs music note
    }

    private void OnSoundClick(object sender, RoutedEventArgs e)
    {
        if (Selected is { HasSoundtrack: true } g) _ = ToggleSoundtrackAsync(g);
    }

    /// <summary>Start this game's soundtrack, or pause/resume it if it is already the one playing.</summary>
    private async Task ToggleSoundtrackAsync(GameItem g)
    {
        var player = _host.Soundtrack;
        if (player.IsFor(g.Rom)) { player.TogglePause(); return; }
        if (!await EnsureFilesAsync(g.Rom)) return;
        player.Play(g.Rom);
    }

    /// <summary>Old snapshots may know a game has a soundtrack without listing the files; ask the server once.</summary>
    /// <param name="quiet">Autoplay must never pop up a message; a manual request explains what went wrong.</param>
    private async Task<bool> EnsureFilesAsync(RommRom rom, bool quiet = false)
    {
        if (RomFiles.Soundtrack(rom).Count > 0) return true;
        if (_svc.Client is null)
        {
            if (!quiet) await _host.ChoiceAsync("Soundtrack unavailable", "Connect to your server to play this soundtrack.", "OK");
            return false;
        }
        try { rom.Files = (await _svc.Client.GetRomAsync(rom.Id)).Files; }
        catch (RommApiException ex)
        {
            if (!quiet) await _host.ChoiceAsync("Soundtrack unavailable", ex.Message, "OK");
            return false;
        }
        return RomFiles.Soundtrack(rom).Count > 0;
    }

    private async Task SaveSoundtrackOfflineAsync(GameItem g)
    {
        if (!await EnsureFilesAsync(g.Rom)) return;
        using var progress = _host.BeginProgress($"Saving {g.Title} soundtrack");
        try
        {
            var tracks = RomFiles.Soundtrack(g.Rom);
            for (var i = 0; i < tracks.Count; i++)
            {
                var index = i;
                var p = new Progress<(long done, long? total)>(x =>
                    progress.Report(($"Track {index + 1} of {tracks.Count}", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                await _svc.Cache.EnsureAudioAsync(g.Rom, tracks[i], p, progress.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            progress.Dispose();
            await _host.ChoiceAsync("Couldn't save the soundtrack", ex.Message, "OK");
        }
        UpdateSoundCard();
    }

    // ------------------------------------------------------------------ actions

    private async Task PlaySelectedAsync()
    {
        if (Selected is not { } g) return;
        SuggestPopup.IsOpen = false;
        await _host.Play.PlayAsync(g.Rom);
        g.Cached = _svc.Cache.IsRomCached(g.Rom);
        UpdateChips();
        UpdateDetailChips(g);
    }

    /// <summary>Per-game options as a vertical menu (same style as the main menu).</summary>
    private async Task ShowOptionsAsync()
    {
        if (Selected is not { } g) return;
        var player = _host.Soundtrack;
        var actions = new List<Func<Task>>();
        var entries = new List<MenuEntry>();
        void Add(string icon, string label, string? detail, Func<Task> action, bool danger = false)
        {
            entries.Add(new MenuEntry(icon, label, detail, danger));
            actions.Add(action);
        }

        Add("", "Play game", g.Cached ? "Downloaded" : "Streams on play", PlaySelectedAsync);

        // Other ROMs of this game (a hack, another region): reachable here instead of cluttering the list.
        foreach (var alt in g.Rom.AlternateVersions)
        {
            var version = alt;
            Add("", $"Play version: {System.IO.Path.GetFileNameWithoutExtension(version.FsName)}",
                _svc.Cache.IsRomCached(version) ? "Downloaded" : Format.Bytes(RomFiles.GameSizeBytes(version)),
                async () => { SuggestPopup.IsOpen = false; await _host.Play.PlayAsync(version); });
        }

        Add("", "Your progress", "Status, completion, rating", () => EditProgressAsync(g));

        if (g.HasSoundtrack)
        {
            var mine = player.IsFor(g.Rom);
            var label = !mine ? "Play soundtrack" : player.State == SoundtrackState.Paused ? "Resume soundtrack" : "Pause soundtrack";
            Add(mine && player.State == SoundtrackState.Playing ? "" : "", label, mine ? player.Source : "Streams from your server", () => ToggleSoundtrackAsync(g));
            if (mine) Add("", "Stop soundtrack", null, () => { _autoplayStoppedFor = g.Rom.Id; player.Stop(); return Task.CompletedTask; }); // stopped on purpose: autoplay stays off for this game

            var tracks = RomFiles.Soundtrack(g.Rom);
            if (tracks.Count == 0 || !tracks.All(t => _svc.Cache.IsAudioCached(g.Rom, t)))
                Add("", "Save soundtrack for offline", Format.Bytes(tracks.Sum(t => t.FileSizeBytes)), () => SaveSoundtrackOfflineAsync(g));
        }

        if (g.Cached)
            Add("", "Remove downloaded game", Format.Bytes(RomFiles.GameSizeBytes(g.Rom)), () =>
            {
                _svc.Cache.RemoveRom(g.Rom);
                g.Cached = false;
                UpdateChips();
                UpdateDetailChips(g);
                return Task.CompletedTask;
            }, danger: true);

        var pick = await _host.ShowMenuAsync(g.Title, entries, null);
        if (pick >= 0 && pick < actions.Count) await actions[pick]();
        ApplyAutoplay(); // autoplay waits while a menu is open; pick it up again now
    }

    // ------------------------------------------------------------------ navigation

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
        // Hand focus back to the window. Clearing it would leave nothing focused, and then WPF stops delivering
        // key presses to the window at all (arrows, Enter, F-keys would all go dead until a click).
        Keyboard.Focus(this); // this view is Focusable, so it can safely take over from the search box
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
                if (IsTopLevel && List.SelectedIndex <= 0) return false;   // up from the first game reaches the tab bar
                if (searching) HideSearch(false);
                Move(-1);
                return true;
            case InputAction.Down:
                if (searching && SuggestPopup.IsOpen) { MoveSuggestion(1); return true; }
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
                // Controller: on-screen keyboard. Keyboard/mouse: type straight into the box (with the dropdown).
                if (_host.UsingController) _ = EditWithKeyboardAsync(); else ShowSearch();
                return true;
            case InputAction.Options: _ = ShowOptionsAsync(); return true;
            case InputAction.Soundtrack:
                if (Selected is { HasSoundtrack: true } game) { _ = ToggleSoundtrackAsync(game); return true; }
                return false; // no soundtrack here: let the main window pause/resume whatever is playing
            case InputAction.Accept:
                if (searching)
                {
                    if (SuggestPopup.IsOpen && SuggestList.SelectedItem is Suggestion s) PickSuggestion(s); else HideSearch(false);
                }
                else _ = PlaySelectedAsync();
                return true;
            case InputAction.Back:
                if (searching || SearchBox.Text.Length > 0) { HideSearch(true); return true; }
                // (Back first clears an active search, then leaves the list.)
                if (IsTopLevel) return false;   // the main window takes Back from a main page
                _host.GoBack();
                return true;
            case InputAction.Menu: _ = _host.ShowMainMenuAsync(); return true;
        }
        return false;
    }
}
