using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

internal static class DialogUi
{
    public static Border Card(Control content) => new()
    {
        Background = Palette.Panel, CornerRadius = new CornerRadius(12), Padding = new Thickness(40, 32, 40, 32),
        MinWidth = 640, MaxWidth = 960, Child = content,
    };

    public static TextBlock Text(string s, double size, bool muted = false) => new()
    {
        Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16),
        Foreground = muted ? Palette.Muted : Palette.Fg,
    };

    /// <summary>
    /// Colours a button. The theme draws a hovered or pressed button in colours of its own, over the ones set on it, so a
    /// button under a resting pointer would never show the controller's highlight; the same colours are given for those states.
    /// </summary>
    public static void Paint(Button b, IBrush background, IBrush foreground)
    {
        b.Background = background;
        b.Foreground = foreground;
        foreach (var state in new[] { "PointerOver", "Pressed" })
        {
            b.Resources["ButtonBackground" + state] = background;
            b.Resources["ButtonForeground" + state] = foreground;
            b.Resources["ButtonBorderBrush" + state] = Brushes.Transparent;
        }
    }

    public static Button PlainButton(string text, Action click)
    {
        var b = new Button
        {
            Content = text, FontSize = 22, Padding = new Thickness(28, 10), Background = Palette.PanelHi, Foreground = Palette.Fg,
            Focusable = false, Margin = new Thickness(12, 0, 0, 0),
        };
        b.Click += (_, _) => click();
        return b;
    }
}

/// <summary>Modal message with a row of buttons. Completes with the chosen index, or -1 when dismissed with Back.</summary>
public sealed class ChoiceDialog : ContentControl, IInputHandler
{
    private readonly Button[] _buttons;
    private readonly TaskCompletionSource<int> _tcs = new();
    private int _index;

    public Task<int> Result => _tcs.Task;

    public ChoiceDialog(string title, string message, string[] options, InputSource device, int defaultIndex = 0)
    {
        _index = Math.Clamp(defaultIndex, 0, options.Length - 1);
        var stack = new StackPanel();
        stack.Children.Add(DialogUi.Text(title, 34));
        stack.Children.Add(DialogUi.Text(message, 20, muted: true));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        _buttons = options.Select((o, i) =>
        {
            var b = DialogUi.PlainButton(o, () => _tcs.TrySetResult(i));
            b.PointerMoved += (_, _) => { if (_index != i) { _index = i; Highlight(); } };   // see MenuPanel: real movement only
            row.Children.Add(b);
            return b;
        }).ToArray();
        stack.Children.Add(row);
        var legend = new HintBar { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        legend.Render(options.Length == 1
            ? [new("Continue", Glyph.Confirm)]
            : [new("Choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);
        stack.Children.Add(legend);
        Content = DialogUi.Card(stack);
        Highlight();
    }

    private void Highlight()
    {
        for (var i = 0; i < _buttons.Length; i++)
            DialogUi.Paint(_buttons[i], i == _index ? Palette.Accent : Palette.PanelHi, i == _index ? Brushes.Black : Palette.Fg);
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Left or InputAction.Up: _index = Math.Max(0, _index - 1); Highlight(); break;
            case InputAction.Right or InputAction.Down: _index = Math.Min(_buttons.Length - 1, _index + 1); Highlight(); break;
            case InputAction.Accept: _tcs.TrySetResult(_index); break;
            case InputAction.Back: _tcs.TrySetResult(_buttons.Length == 1 ? 0 : -1); break;
        }
        return true;   // modal: swallow everything
    }
}

/// <summary>Progress dialog doubling as an <see cref="IProgress{T}"/> and cancellation source. Dispose to close it.</summary>
public sealed class ProgressDialog : ContentControl, IInputHandler, IProgress<(string stage, double fraction)>, IDisposable
{
    private readonly TextBlock _stage;
    private readonly ProgressBar _bar;
    private readonly CancellationTokenSource _cts = new();
    private readonly Action _onClose;

    public CancellationToken Token => _cts.Token;

    public ProgressDialog(string title, Action onClose, InputSource device)
    {
        _onClose = onClose;
        _stage = DialogUi.Text("Starting…", 20, muted: true);
        _bar = new ProgressBar { Height = 14, Minimum = 0, Maximum = 1, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 16), Foreground = Palette.Accent };
        var stack = new StackPanel { Width = 720 };
        stack.Children.Add(DialogUi.Text(title, 30));
        stack.Children.Add(_stage);
        stack.Children.Add(_bar);
        var cancel = DialogUi.PlainButton("Cancel", () => _cts.Cancel());
        cancel.Margin = new Thickness(0);
        var legend = new HintBar { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        legend.Render([new("Cancel", Glyph.Back)], device);
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { cancel, legend } });
        Content = DialogUi.Card(stack);
    }

    public void Report((string stage, double fraction) value) =>
        Dispatcher.UIThread.Post(() =>
        {
            _stage.Text = value.stage;
            _bar.IsIndeterminate = double.IsNaN(value.fraction);
            if (!double.IsNaN(value.fraction)) _bar.Value = Math.Clamp(value.fraction, 0, 1);
        });

    public bool Handle(InputAction action)
    {
        if (action == InputAction.Back) _cts.Cancel();
        return true;
    }

    private bool _disposed;

    /// <summary>Idempotent: callers may dispose explicitly and again via <c>using</c>.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _onClose();
        _cts.Dispose();
    }
}

/// <summary>
/// A question with long notes under it (the update question): the notes sit in a scrollable area laid out from their structure
/// (headings, bullets with space above and below a list), so all of them can be read. Up / Down (or the wheel) scroll the notes,
/// Left / Right choose a button. Completes with the chosen index, or -1 when dismissed with Back.
/// </summary>
public sealed class NotesChoiceDialog : ContentControl, IInputHandler
{
    private readonly Button[] _buttons;
    private readonly ScrollViewer _scroll;
    private readonly TaskCompletionSource<int> _tcs = new();
    private int _index;

    public Task<int> Result => _tcs.Task;

    /// <summary>The notes' scroll area, so a test can look at how far it has been scrolled.</summary>
    internal ScrollViewer Scroller => _scroll;

    public NotesChoiceDialog(string title, string header, IReadOnlyList<RommFrontend.Core.Updates.NoteBlock> notes, string[] options, InputSource device, double maxNotesHeight)
    {
        var stack = new StackPanel { Width = 780 };
        stack.Children.Add(DialogUi.Text(title, 34));
        stack.Children.Add(DialogUi.Text(header, 20, muted: true));

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(160, maxNotesHeight), Content = BuildNotes(notes),
        };
        if (notes.Count > 0)
        {
            stack.Children.Add(new Border
            {
                Background = Palette.Bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 12, 12, 12), Margin = new Thickness(0, 4, 0, 0), Child = _scroll,
                BorderBrush = Palette.PanelHi, BorderThickness = new Thickness(1),
            });
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        _buttons = options.Select((o, i) =>
        {
            var b = DialogUi.PlainButton(o, () => _tcs.TrySetResult(i));
            b.PointerEntered += (_, _) => { _index = i; Highlight(); };
            row.Children.Add(b);
            return b;
        }).ToArray();
        stack.Children.Add(row);
        var legend = new HintBar { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        legend.Render([new("Scroll / choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);
        stack.Children.Add(legend);
        Content = new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(12), Padding = new Thickness(40, 32, 40, 28), Child = stack,
        };
        Highlight();
    }

    /// <summary>
    /// Lays the notes out from their kinds: headings with air above, paragraphs, bullets with a hanging "•", and a gap above the
    /// first bullet of a list and below the last, so a list never runs into the line before or after it.
    /// </summary>
    private static Control BuildNotes(IReadOnlyList<RommFrontend.Core.Updates.NoteBlock> notes)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        for (var i = 0; i < notes.Count; i++)
        {
            var block = notes[i];
            var previous = i > 0 ? notes[i - 1].Kind : (RommFrontend.Core.Updates.NoteKind?)null;
            var isListItem = block.Kind is RommFrontend.Core.Updates.NoteKind.Bullet or RommFrontend.Core.Updates.NoteKind.SubBullet;
            var previousIsListItem = previous is RommFrontend.Core.Updates.NoteKind.Bullet or RommFrontend.Core.Updates.NoteKind.SubBullet;
            var top = i == 0 ? 0
                : block.Kind == RommFrontend.Core.Updates.NoteKind.Heading ? 22
                : block.Kind == RommFrontend.Core.Updates.NoteKind.Subheading ? 16
                : isListItem ? (previousIsListItem ? 4 : 10)                       // space above the first bullet of a list
                : previousIsListItem ? 12                                           // and below its last
                : 8;

            Control visual = block.Kind switch
            {
                RommFrontend.Core.Updates.NoteKind.Heading => Note(block.Text, 24, FontWeight.SemiBold, Palette.Fg),
                RommFrontend.Core.Updates.NoteKind.Subheading => Note(block.Text, 20, FontWeight.SemiBold, Palette.Fg),
                RommFrontend.Core.Updates.NoteKind.Bullet => Bullet(block.Text, 0),
                RommFrontend.Core.Updates.NoteKind.SubBullet => Bullet(block.Text, 28),
                RommFrontend.Core.Updates.NoteKind.Row => Note(block.Text, 16, FontWeight.Normal, Palette.Muted),
                _ => Note(block.Text, 18, FontWeight.Normal, Palette.Fg),
            };
            visual.Margin = new Thickness(visual.Margin.Left, top, 0, 0);
            panel.Children.Add(visual);
        }
        return panel;
    }

    private static TextBlock Note(string text, double size, FontWeight weight, IBrush brush) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = brush, TextWrapping = TextWrapping.Wrap };

    private static Control Bullet(string text, double indent)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(indent, 0, 0, 0) };
        var dot = Note("\u2022", 18, FontWeight.Normal, Palette.Muted);
        dot.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(dot);
        var body = Note(text, 18, FontWeight.Normal, Palette.Fg);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }

    private void Highlight()
    {
        for (var i = 0; i < _buttons.Length; i++)
        {
            _buttons[i].Background = i == _index ? Palette.Accent : Palette.PanelHi;
            _buttons[i].Foreground = i == _index ? Brushes.Black : Palette.Fg;
        }
    }

    private void ScrollBy(double pixels)
    {
        var max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
        _scroll.Offset = new Vector(0, Math.Clamp(_scroll.Offset.Y + pixels, 0, max));
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Up: ScrollBy(-72); break;
            case InputAction.Down: ScrollBy(72); break;
            case InputAction.PageLeft: ScrollBy(-_scroll.Viewport.Height * 0.9); break;
            case InputAction.PageRight: ScrollBy(_scroll.Viewport.Height * 0.9); break;
            case InputAction.Left: _index = Math.Max(0, _index - 1); Highlight(); break;
            case InputAction.Right: _index = Math.Min(_buttons.Length - 1, _index + 1); Highlight(); break;
            case InputAction.Accept: _tcs.TrySetResult(_index); break;
            case InputAction.Back: _tcs.TrySetResult(-1); break;
        }
        return true;   // modal: swallow everything
    }
}

/// <summary>Where a game is up to, as the "Playing" dialog tells it.</summary>
public enum PlayingStage { Starting, Playing, Closing }

/// <summary>
/// Covers the window while a game runs in its emulator (this window stays where it is, so it is already there, with the
/// answer to "is it starting?", the moment the emulator closes). It swallows all input: the game has the controller.
/// Dispose to close it.
/// </summary>
public sealed class PlayingDialog : ContentControl, IInputHandler, IDisposable
{
    private readonly TextBlock _status;
    private readonly ProgressBar _bar;
    private readonly Button _stop;
    private readonly string _emulator;
    private readonly Action _onClose;
    private bool _disposed;

    public PlayingStage Stage { get; private set; } = PlayingStage.Starting;

    /// <param name="stop">Closes the running game (the "Stop game" button, for a mouse).</param>
    public PlayingDialog(string game, string emulator, Action stop, Action onClose, InputSource device)
    {
        _emulator = emulator;
        _onClose = onClose;
        _status = DialogUi.Text("", 22, muted: true);
        _bar = new ProgressBar { Height = 10, IsIndeterminate = true, Margin = new Thickness(0, 4, 0, 20), Foreground = Palette.Accent };
        _stop = DialogUi.PlainButton("Stop game", stop);
        _stop.Margin = new Thickness(0);

        var stack = new StackPanel { Width = 720 };
        stack.Children.Add(DialogUi.Text("Playing", 22, muted: true));
        var title = DialogUi.Text(game, 38);
        title.FontWeight = FontWeight.SemiBold;
        stack.Children.Add(title);
        stack.Children.Add(_status);
        stack.Children.Add(_bar);
        stack.Children.Add(DialogUi.Text(
            "To close the game from your controller, hold " + (device == InputSource.PlayStation ? "Share and Options" : "Back and Start") + " together.", 17, muted: true));
        stack.Children.Add(_stop);
        Content = DialogUi.Card(stack);
        Set(PlayingStage.Starting);
    }

    /// <summary>The wording for a stage.</summary>
    public static string StatusText(PlayingStage stage, string emulator) => stage switch
    {
        PlayingStage.Starting => $"Starting {emulator}\u2026",
        PlayingStage.Playing => $"Playing in {emulator}. Close the emulator to come back here.",
        _ => "Game closed \u2014 putting things away\u2026",
    };

    public void Set(PlayingStage stage) =>
        Dispatcher.UIThread.Post(() =>
        {
            Stage = stage;
            _status.Text = StatusText(stage, _emulator);
            _bar.IsVisible = stage != PlayingStage.Playing;     // the bar shows something is happening, not while you are playing
            _stop.IsVisible = stage != PlayingStage.Closing;
        });

    public bool Handle(InputAction action) => true;   // the game has the controller: nothing here reacts

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _onClose();
    }
}

/// <summary>One row in a <see cref="MenuPanel"/>. <paramref name="Icon"/> names one of <see cref="Icons"/>.</summary>
public sealed record MenuEntry(string Icon, string Label, string? Detail = null, bool Danger = false);

/// <summary>
/// A real menu: a full-height panel docked to the right edge with a vertical list of items.
/// Completes with the chosen index, or -1 if closed.
/// </summary>
public sealed class MenuPanel : ContentControl, IInputHandler
{
    private readonly IReadOnlyList<MenuEntry> _items;
    private readonly List<Border> _rows = new();
    private readonly List<TextBlock> _labels = new();
    private readonly List<TextBlock?> _details = [];
    private readonly TaskCompletionSource<int> _tcs = new();
    private int _index;

    public Task<int> Result => _tcs.Task;

    public MenuPanel(string title, IReadOnlyList<MenuEntry> items, string? footer, InputSource device)
    {
        _items = items;

        var list = new StackPanel { Margin = new Thickness(0, 22, 0, 0) };
        for (var i = 0; i < items.Count; i++)
        {
            // A little air before the destructive item so it reads as a separate group.
            var row = BuildRow(items[i], i, gap: items[i].Danger && i > 0);
            _rows.Add(row);
            list.Children.Add(row);
        }

        var hints = new HintBar { Margin = new Thickness(0, 14, 0, 0) };
        hints.Render([new("Choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        layout.Children.Add(new TextBlock { Text = title, FontSize = 40, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg });
        Grid.SetRow(list, 1);
        layout.Children.Add(list);

        var bottom = new StackPanel();
        if (footer != null) bottom.Children.Add(new TextBlock { Text = footer, FontSize = 15, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left });
        bottom.Children.Add(hints);
        Grid.SetRow(bottom, 2);
        layout.Children.Add(bottom);

        Content = new Border
        {
            // As wide as its longest row needs (so values such as "4x · this game (platform: 2x)" are not cut off), within limits.
            MinWidth = 560, MaxWidth = 980, Background = Palette.Panel, Padding = new Thickness(36, 40, 36, 28),
            BorderBrush = Palette.Accent, BorderThickness = new Thickness(2, 0, 0, 0),
            Child = layout,
        };
        Highlight();
    }

    private Border BuildRow(MenuEntry entry, int index, bool gap)
    {
        var color = entry.Danger ? Palette.Hex("#F85149") : Palette.Fg;
        var label = new TextBlock { Text = entry.Label, FontSize = 24, Foreground = color, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _labels.Add(label);
        _details.Add(null);

        var line = new DockPanel();
        var icon = Icons.Make(entry.Icon, 24, color);
        icon.Margin = new Thickness(0, 0, 16, 0);
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        if (!string.IsNullOrEmpty(entry.Detail))
        {
            var detail = new TextBlock
            {
                Text = entry.Detail, FontSize = 15, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, MaxWidth = 460,
            };
            _details[^1] = detail;
            DockPanel.SetDock(detail, Dock.Right);
            line.Children.Add(detail);
        }
        line.Children.Add(label);

        var row = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 14), Margin = new Thickness(0, gap ? 22 : 3, 0, 3),
            Background = Brushes.Transparent, Child = line,
        }.Hand();
        // The highlight follows the mouse only when the mouse really moves. "Pointer entered" also fires when the list changes
        // under a pointer that is just resting there, and that kept overriding the controller.
        row.PointerMoved += (_, _) => { if (_index != index) { _index = index; Highlight(); } };
        row.PointerReleased += (_, _) => _tcs.TrySetResult(index);
        return row;
    }

    private void Highlight()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var on = i == _index;
            _rows[i].Background = on ? Palette.Accent : Brushes.Transparent;
            // Dark text on the accent bar; the danger item keeps its colour so it still reads as destructive.
            _labels[i].Foreground = on ? Brushes.Black : _items[i].Danger ? Palette.Hex("#F85149") : Palette.Fg;
            // The value beside a row (muted grey) would disappear on the accent bar, so it turns dark with the label.
            if (_details[i] is { } detail) detail.Foreground = on ? Brushes.Black : Palette.Muted;
        }
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Up: _index = Math.Max(0, _index - 1); Highlight(); break;
            case InputAction.Down: _index = Math.Min(_items.Count - 1, _index + 1); Highlight(); break;
            case InputAction.Accept: _tcs.TrySetResult(_index); break;
            case InputAction.Back or InputAction.Menu: _tcs.TrySetResult(-1); break;
        }
        return true;
    }
}
