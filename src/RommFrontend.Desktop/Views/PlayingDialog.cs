using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>Where a game is up to, as the "Playing" screen tells it.</summary>
public enum PlayingStage { Starting, Playing, Closing }

/// <summary>What the "Playing" screen shows about a game.</summary>
/// <param name="Game">The game's title.</param>
/// <param name="Emulator">What plays it ("RetroArch · Genesis Plus GX", "Dolphin").</param>
/// <param name="Chips">Short facts shown as chips under the title (platform, emulator, resume).</param>
/// <param name="TotalPlayed">"4h 20m", or "Not played".</param>
/// <param name="LastPlayed">"Yesterday", "3 days ago", "Never".</param>
public sealed record PlayingInfo(string Game, string Emulator, IReadOnlyList<string> Chips, string TotalPlayed, string LastPlayed);

/// <summary>
/// Fills the window while a game runs in its emulator (this window stays where it is, so it is already there, with the answer
/// to "is it starting?", the moment the emulator closes): the game's cover, its name and what plays it, how long this session
/// has been going, and a line of stages that follows what is really happening (emulator started, playing, saving progress).
/// It swallows all input: the game has the controller. Dispose to close it.
/// </summary>
public sealed class PlayingDialog : ContentControl, IInputHandler, IDisposable
{
    private readonly PlayingInfo _info;
    private readonly Action _onClose;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly Border _cover;
    private readonly Border _ring;
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill, IsVisible = false };
    private readonly TextBlock _heading;
    private readonly TextBlock _session;
    private readonly ProgressBar _bar;
    private readonly Border[] _bars;
    private readonly StagePart[] _parts;
    private readonly Button _stop;
    private DateTime? _playingSince;
    private DateTime? _closedAt;
    private string _detail = "";
    private bool _disposed;

    public PlayingStage Stage { get; private set; } = PlayingStage.Starting;

    /// <param name="stop">Closes the running game (the "Stop game" button, for a mouse).</param>
    public PlayingDialog(PlayingInfo info, Action stop, Action onClose, InputSource device)
    {
        _info = info;
        _onClose = onClose;

        // ---- the cover, with a ring that breathes while the game runs
        var letter = new TextBlock
        {
            Text = info.Game.Length > 0 ? char.ToUpperInvariant(info.Game[0]).ToString() : "?", FontSize = 56, FontWeight = FontWeight.SemiBold,
            Foreground = Palette.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _cover = new Border
        {
            Width = 124, Height = 166, CornerRadius = new CornerRadius(8), Background = Palette.PanelHi, ClipToBounds = true,
            Child = new Grid { Children = { letter, _image } },
        };
        _ring = new Border
        {
            Padding = new Thickness(5), CornerRadius = new CornerRadius(13), BorderBrush = Palette.Accent, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18), Child = _cover,
        };

        _heading = new TextBlock { FontSize = 18, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
        var title = new TextBlock
        {
            Text = info.Game, FontSize = 38, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12),
        };

        var chips = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
        foreach (var chip in info.Chips.Where(c => c.Length > 0))
            chips.Children.Add(new Border
            {
                Background = Palette.PanelHi, CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 4), Margin = new Thickness(4, 3),
                Child = new TextBlock { Text = chip, FontSize = 14, Foreground = Palette.Fg },
            });

        // ---- a row that shows something is happening: a bar while it starts or closes, lively bars while it plays
        _bars = Enumerable.Range(0, 5).Select(_ => new Border { Width = 5, Height = 8, CornerRadius = new CornerRadius(2), Background = Palette.Accent, VerticalAlignment = VerticalAlignment.Bottom }).ToArray();
        var equalizer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Height = 24, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var b in _bars) equalizer.Children.Add(b);
        _bar = new ProgressBar { Width = 240, Height = 6, IsIndeterminate = true, Foreground = Palette.Accent, HorizontalAlignment = HorizontalAlignment.Center };
        var activity = new Grid { Height = 24, Margin = new Thickness(0, 0, 0, 18), Children = { _bar, equalizer } };

        // ---- three tiles: this session, total, last time
        _session = new TextBlock { FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center };
        var tiles = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 12, Margin = new Thickness(0, 0, 0, 22) };
        tiles.Children.Add(Tile(_session, "This session"));
        tiles.Children.Add(Tile(new TextBlock { Text = info.TotalPlayed, FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center }, "Total played"));
        tiles.Children.Add(Tile(new TextBlock { Text = info.LastPlayed, FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center }, "Last played"));

        // ---- the stages, which follow what is really happening
        _parts = [new StagePart(), new StagePart(), new StagePart()];
        var stages = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 30 };
        foreach (var p in _parts) stages.Children.Add(p.Panel);

        var centre = new StackPanel { MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in new Control[] { _ring, _heading, title, chips, activity, tiles, stages }) centre.Children.Add(c);

        // ---- the bottom bar: how to close the game
        _stop = DialogUi.PlainButton("Stop game", stop);
        _stop.Margin = new Thickness(0);
        var hint = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        hint.Children.Add(Muted("To close the game from your controller, hold"));
        var pair = KeyNames(device);
        hint.Children.Add(Keycap(pair.First));
        hint.Children.Add(Muted("and"));
        hint.Children.Add(Keycap(pair.Second));
        hint.Children.Add(Muted("together."));
        var bottom = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_stop, Dock.Right);
        bottom.Children.Add(_stop);
        bottom.Children.Add(hint);

        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        root.Children.Add(centre);
        var bar = new Border { Background = Palette.Panel, Padding = new Thickness(36, 16), Child = bottom };
        Grid.SetRow(bar, 1);
        root.Children.Add(bar);
        Content = new Border { Background = Palette.Bg, Child = root };

        _timer.Tick += (_, _) => Animate();
        _timer.Start();
        Set(PlayingStage.Starting);
    }

    // ------------------------------------------------------------------ pieces

    private static Border Tile(Control value, string caption) => new()
    {
        Background = Palette.Panel, CornerRadius = new CornerRadius(10), Padding = new Thickness(26, 12), MinWidth = 150,
        Child = new StackPanel { Children = { value, new TextBlock { Text = caption, FontSize = 13, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) } } },
    };

    private static TextBlock Muted(string text) => new() { Text = text, FontSize = 15, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };

    private static Border Keycap(string text) => new()
    {
        BorderBrush = Palette.Muted, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 2),
        Child = new TextBlock { Text = text, FontSize = 14, Foreground = Palette.Fg, FontWeight = FontWeight.SemiBold },
    };

    /// <summary>The two buttons that close a game on this kind of controller.</summary>
    public static (string First, string Second) KeyNames(InputSource device) =>
        device switch { InputSource.PlayStation => ("Share", "Options"), InputSource.Nintendo => ("Minus", "Plus"), _ => ("Back", "Start") };

    /// <summary>One of the three stages: a mark, then its words.</summary>
    private sealed class StagePart
    {
        public readonly StackPanel Panel = new() { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        public readonly ContentControl Mark = new() { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center };
        public readonly TextBlock Text = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };

        public StagePart() { Panel.Children.Add(Mark); Panel.Children.Add(Text); }

        public void Show(StageState state, string text)
        {
            Text.Text = text;
            Text.Foreground = state == StageState.Pending ? Palette.Muted : Palette.Fg;
            Mark.Content = state switch
            {
                StageState.Done => Icons.Make("check", 18, Palette.Hex("#3FB950")),
                StageState.Active => new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Palette.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                _ => new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), BorderBrush = Palette.Muted, BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
        }
    }

    public enum StageState { Pending, Active, Done }

    // ------------------------------------------------------------------ state

    /// <summary>The wording of the three stages for a stage of the game: what each says and whether it is done, going on or still to come.</summary>
    public static IReadOnlyList<(StageState State, string Text)> StageLine(PlayingStage stage, string emulator, string detail, string played) => stage switch
    {
        PlayingStage.Starting => [(StageState.Active, $"Starting {emulator}…"), (StageState.Pending, "Playing"), (StageState.Pending, "Saving progress")],
        PlayingStage.Playing => [(StageState.Done, $"{emulator} started"), (StageState.Active, "Playing"), (StageState.Pending, "Saving progress")],
        _ => [(StageState.Done, $"{emulator} closed"), (StageState.Done, played.Length > 0 ? $"Played {played}" : "Played"), (StageState.Active, detail.Length > 0 ? detail : "Saving progress…")],
    };

    /// <summary>The heading above the game's name for a stage.</summary>
    public static string Heading(PlayingStage stage, string emulator) => stage switch
    {
        PlayingStage.Starting => $"Starting {emulator}…",
        PlayingStage.Playing => $"Now playing in {emulator}",
        _ => "Game closed",
    };

    /// <summary>"12:34", or "1:02:03" once it passes an hour.</summary>
    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    /// <summary>How long the game has been played: running while it plays, and fixed from the moment it closes.</summary>
    private TimeSpan? Elapsed() => _playingSince is { } since ? (_closedAt ?? DateTime.UtcNow) - since : null;

    private string Played() => Elapsed() is { } t ? StatsShort(t) : "";

    private static string StatsShort(TimeSpan t) => t.TotalMinutes < 1 ? "under a minute" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes:00} min";

    public void Set(PlayingStage stage) =>
        Dispatcher.UIThread.Post(() =>
        {
            Stage = stage;
            if (stage == PlayingStage.Playing) _playingSince ??= DateTime.UtcNow;
            if (stage == PlayingStage.Closing) _closedAt ??= DateTime.UtcNow;
            Refresh();
        });

    /// <summary>What the "saving progress" stage says (for example that the saves are going to the server).</summary>
    public void SetDetail(string detail) =>
        Dispatcher.UIThread.Post(() => { _detail = detail; Refresh(); });

    /// <summary>Shows the game's cover when it has been fetched (the letter tile shows until then, and when there is none).</summary>
    public void SetCover(Bitmap? cover) =>
        Dispatcher.UIThread.Post(() =>
        {
            _image.Source = cover;
            _image.IsVisible = cover is not null;
        });

    private void Refresh()
    {
        _heading.Text = Heading(Stage, _info.Emulator);
        var line = StageLine(Stage, _info.Emulator, _detail, Played());
        for (var i = 0; i < 3; i++) _parts[i].Show(line[i].State, line[i].Text);
        _bar.IsVisible = Stage != PlayingStage.Playing;     // a bar while something is starting or closing
        foreach (var b in _bars) b.IsVisible = Stage == PlayingStage.Playing;   // lively bars while you play
        _stop.IsVisible = Stage != PlayingStage.Closing;
        _session.Text = Elapsed() is { } t ? Clock(t) : "—";
    }

    private double _phase;

    private void Animate()
    {
        _phase += 0.12;
        if (Stage == PlayingStage.Playing)
        {
            _ring.Opacity = 0.65 + 0.35 * Math.Sin(_phase * 0.6);   // the ring breathes
            for (var i = 0; i < _bars.Length; i++) _bars[i].Height = 12 + 10 * Math.Sin(_phase + i * 0.9);
        }
        else _ring.Opacity = 0.5;
        if (Elapsed() is { } t) _session.Text = Clock(t);
    }

    public bool Handle(InputAction action) => true;   // the game has the controller: nothing here reacts

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _onClose();
    }
}
