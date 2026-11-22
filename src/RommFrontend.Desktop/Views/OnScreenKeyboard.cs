using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One dropdown/side-list entry offered while typing.</summary>
public sealed record Suggestion(string Title, string? Detail, object? Tag);

/// <param name="Cancelled">The player backed out (Esc, or the Back button) instead of choosing Done. Callers that do not care still get the text typed so far.</param>
public sealed record KeyboardResult(string Text, Suggestion? Picked, bool Cancelled = false);

public sealed class KeyboardOptions
{
    public string Title { get; init; } = "";
    public string Initial { get; init; } = "";

    /// <summary>A line or two under the title saying what is wanted (wraps).</summary>
    public string Subtitle { get; init; } = "";

    /// <summary>The most characters that can be typed.</summary>
    public int MaxLength { get; init; } = 200;

    /// <summary>Show how many characters have been typed out of <see cref="MaxLength"/>.</summary>
    public bool ShowCount { get; init; }

    /// <summary>Several lines: a key adds a new line (for text such as steps to repeat a problem).</summary>
    public bool Multiline { get; init; }

    /// <summary>Show dots instead of characters (passwords / tokens).</summary>
    public bool Masked { get; init; }

    /// <summary>Matches for the text typed so far, best first. Null = no suggestion list.</summary>
    public Func<string, IReadOnlyList<Suggestion>>? Suggest { get; init; }

    /// <summary>Called on every edit so the screen behind can update live.</summary>
    public Action<string>? TextChanged { get; init; }
}

/// <summary>Receives typed characters when a physical keyboard is used while a dialog is open.</summary>
public interface ITextSink
{
    void TypeText(string text);
    void Backspace();
}

/// <summary>
/// Controller-driven on-screen keyboard with a live suggestion list.
/// D-pad moves, A types, X backspace, Y space, LB shift, Start done, B close. Mouse clicks work too.
/// </summary>
public sealed class OnScreenKeyboard : ContentControl, IInputHandler, ITextSink
{
    private enum Kind { Char, Space, Newline, Backspace, Clear, Shift, Done }
    private enum Zone { Keys, Suggestions }

    private sealed class Key
    {
        public string Label = "";
        public Kind Kind;
        public char Ch;
        /// <summary>What Shift types instead of <see cref="Ch"/> when it isn't a letter (null = the key has no shifted character).</summary>
        public char? ShiftCh;
        public double Weight = 1;
        public Border Visual = null!;
        public TextBlock Text = null!;
    }

    private readonly KeyboardOptions _options;
    private readonly TaskCompletionSource<KeyboardResult> _tcs = new();
    private readonly List<Key[]> _rows;
    private readonly double[][] _centers;
    private readonly TextBlock _query = new() { FontSize = 26, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Fg };   // long text (such as command-line arguments) wraps instead of being cut off
    private readonly StackPanel _suggestionPanel = new();
    private readonly TextBlock _count = new() { FontSize = 14, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -6, 6, 8) };
    private string _text;
    private bool _shift;
    private Zone _zone = Zone.Keys;
    private int _row = 1, _col = 4;   // start on "t"
    private IReadOnlyList<Suggestion> _suggestions = [];
    private int _suggestionIndex;

    public Task<KeyboardResult> Result => _tcs.Task;

    /// <summary>The text typed so far.</summary>
    public string Text => _text;

    public OnScreenKeyboard(KeyboardOptions options, InputSource device)
    {
        _options = options;
        _text = options.Initial;

        static Key[] Chars(string s) => s.Select(c => new Key { Label = c.ToString(), Kind = Kind.Char, Ch = c }).ToArray();
        // The last two symbol keys are the quote and the backslash (command-line arguments and Windows paths need them); the
        // parentheses that used to be there are what Shift types on those two keys.
        static Key[] SymbolRow() =>
        [
            .. Chars("/_@&!?,="),
            new Key { Label = "\"", Kind = Kind.Char, Ch = '"', ShiftCh = '(' },
            new Key { Label = "\\", Kind = Kind.Char, Ch = '\\', ShiftCh = ')' },
        ];
        _rows =
        [
            Chars("1234567890"),
            Chars("qwertyuiop"),
            Chars("asdfghjkl'"),
            Chars("zxcvbnm-.:"),
            SymbolRow(),
            [
                new Key { Label = "⇧ Shift", Kind = Kind.Shift, Weight = 1.5 },
                new Key { Label = "Space", Kind = Kind.Space, Weight = options.Multiline ? 2.5 : 3.5 },
                .. (options.Multiline ? [new Key { Label = "↵ New line", Kind = Kind.Newline, Weight = 1.6 }] : Array.Empty<Key>()),
                new Key { Label = "⌫", Kind = Kind.Backspace, Weight = 1.5 },
                new Key { Label = "Clear", Kind = Kind.Clear, Weight = 1.5 },
                new Key { Label = "Done", Kind = Kind.Done, Weight = 2 },
            ],
        ];
        _centers = _rows.Select(r =>
        {
            double acc = 0;
            return r.Select(k => { double c = acc + k.Weight / 2; acc += k.Weight; return c; }).ToArray();
        }).ToArray();

        Content = Build(device);
        Changed(notify: false);
        Refresh();
    }

    // ------------------------------------------------------------------ layout

    private Control Build(InputSource device)
    {
        StackPanel keys = new() { Width = 700 };
        foreach (Key[] row in _rows)
        {
            Grid grid = new() { Margin = new Thickness(0, 0, 0, 6) };
            for (int c = 0; c < row.Length; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(row[c].Weight, GridUnitType.Star));
                Key key = row[c];
                key.Text = new TextBlock
                {
                    Text = key.Label, FontSize = key.Kind == Kind.Char ? 24 : 18, FontWeight = FontWeight.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center, Foreground = Palette.Fg,
                };
                // On a pad, name the button that triggers each special key (e.g. "Space / Triangle").
                if (device != InputSource.KeyboardMouse && ShortcutFor(key.Kind) is { } shortcut)
                {
                    key.Text.Inlines!.Add(new LineBreak());
                    key.Text.Inlines.Add(new Run(ButtonLabels.Name(device, shortcut)) { FontSize = 11, FontWeight = FontWeight.Normal });
                }
                key.Visual = new Border
                {
                    Height = 52, Margin = new Thickness(3, 0, 3, 0), CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(2), Child = key.Text,
                }.Hand();
                Key captured = key;
                (int r, int col) = (_rows.IndexOf(row), c);
                key.Visual.PointerReleased += (_, _) => { _zone = Zone.Keys; _row = r; _col = col; Press(captured); Refresh(); };
                Grid.SetColumn(key.Visual, c);
                grid.Children.Add(key.Visual);
            }
            keys.Children.Add(grid);
        }

        Border queryBox = new()
        {
            Background = Palette.Bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 10, 16, 10),
            Margin = new Thickness(3, 0, 3, 12), Child = _query, MinHeight = 28,
            MaxWidth = 760,   // about the width of the keys: longer text wraps onto more lines instead of running off the screen
        };

        HintBar hints = new() { Margin = new Thickness(3, 8, 0, 0) };
        hints.Render(device == InputSource.KeyboardMouse
            ? [new("Done", Glyph.Menu), new("Back", Glyph.Back)]
            : [new("Type", Glyph.Confirm), new("Backspace", Glyph.Search), new("Space", Glyph.Options), new("Shift", Glyph.PageLeft), new("Done", Glyph.Menu), new("Back", Glyph.Back)],
            device);

        StackPanel left = new();
        left.Children.Add(new TextBlock { Text = _options.Title, FontSize = 22, FontWeight = FontWeight.SemiBold, Margin = new Thickness(3, 0, 0, _options.Subtitle.Length > 0 ? 4 : 10), Foreground = Palette.Fg, TextWrapping = TextWrapping.Wrap, MaxWidth = 700 });
        if (_options.Subtitle.Length > 0)
            left.Children.Add(new TextBlock { Text = _options.Subtitle, FontSize = 15, Foreground = Palette.Muted, Margin = new Thickness(3, 0, 0, 10), TextWrapping = TextWrapping.Wrap, MaxWidth = 700 });
        left.Children.Add(queryBox);
        if (_options.ShowCount) left.Children.Add(_count);
        left.Children.Add(keys);
        left.Children.Add(hints);

        Grid root = new();
        root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        if (_options.Suggest != null)
        {
            root.ColumnDefinitions.Add(new ColumnDefinition(28, GridUnitType.Pixel));
            root.ColumnDefinitions.Add(new ColumnDefinition(380, GridUnitType.Pixel));
            StackPanel right = new()
            {
                Children =
                {
                    new TextBlock { Text = "Matches", FontSize = 16, Foreground = Palette.Muted, Margin = new Thickness(4, 4, 0, 10) },
                    _suggestionPanel,
                },
            };
            Grid.SetColumn(right, 2);
            root.Children.Add(right);
        }
        root.Children.Add(left);

        return new Border { Background = Palette.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(28, 22, 28, 22), Child = root };
    }

    private static Glyph? ShortcutFor(Kind kind) => kind switch
    {
        Kind.Shift => Glyph.PageLeft,
        Kind.Space => Glyph.Options,
        Kind.Backspace => Glyph.Search,
        Kind.Done => Glyph.Menu,
        _ => null,
    };

    // ------------------------------------------------------------------ state

    private Key CurrentKey => _rows[_row][_col];

    private void Refresh()
    {
        foreach ((Key[]? row, int r) in _rows.Select((row, i) => (row, i)))
            foreach ((Key? key, int c) in row.Select((k, i) => (k, i)))
            {
                bool selected = _zone == Zone.Keys && r == _row && c == _col;
                bool shiftOn = key.Kind == Kind.Shift && _shift;
                key.Visual.Background = selected ? Palette.Accent : Palette.PanelHi;
                key.Visual.BorderBrush = shiftOn ? Palette.Accent : Brushes.Transparent;
                key.Text.Foreground = selected ? Brushes.Black : Palette.Fg;
                if (key.Kind == Kind.Char && (char.IsLetter(key.Ch) || key.ShiftCh is not null))
                    key.Text.Text = TypedBy(key).ToString();
            }

        RefreshQuery();
        RefreshSuggestions();
    }

    private void RefreshQuery()
    {
        _count.Text = $"{_text.Length} / {_options.MaxLength}";
        _query.Inlines!.Clear();
        if (_text.Length == 0)
        {
            _query.Inlines.Add(new Run("Start typing…") { Foreground = Palette.Muted });
            return;
        }
        string shown = _options.Masked ? new string('●', _text.Length) : _text;
        _query.Inlines.Add(new Run(shown) { Foreground = Palette.Fg });
        _query.Inlines.Add(new Run("▏") { Foreground = Palette.Accent });
    }

    private void RefreshSuggestions()
    {
        if (_options.Suggest == null) return;
        _suggestionPanel.Children.Clear();

        if (_suggestions.Count == 0)
        {
            _suggestionPanel.Children.Add(new TextBlock
            {
                Text = _text.Trim().Length == 0 ? "Matching games appear here as you type." : "No matches.",
                FontSize = 16, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 0),
            });
            return;
        }

        for (int i = 0; i < _suggestions.Count; i++)
        {
            Suggestion s = _suggestions[i];
            bool selected = _zone == Zone.Suggestions && i == _suggestionIndex;
            DockPanel dock = new();
            if (!string.IsNullOrEmpty(s.Detail))
            {
                TextBlock detail = new() { Text = s.Detail, FontSize = 14, Foreground = selected ? Brushes.Black : Palette.Muted, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(detail, Dock.Right);
                dock.Children.Add(detail);
            }
            dock.Children.Add(new TextBlock { Text = s.Title, FontSize = 19, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = selected ? Brushes.Black : Palette.Fg });
            Border row = new Border
            {
                Child = dock, Padding = new Thickness(12, 7), CornerRadius = new CornerRadius(6),
                Background = selected ? Palette.Accent : _suggestionIndex == i ? Palette.PanelHi : Brushes.Transparent,
            }.Hand();
            Suggestion picked = s;
            row.PointerReleased += (_, _) => Complete(picked);
            _suggestionPanel.Children.Add(row);
        }
    }

    /// <summary>Text changed: tell the screen behind and refresh the matches.</summary>
    private void Changed(bool notify = true)
    {
        if (notify) _options.TextChanged?.Invoke(_text);
        _suggestions = _options.Suggest?.Invoke(_text) ?? [];
        _suggestionIndex = 0;
        if (_suggestions.Count == 0) _zone = Zone.Keys;
    }

    private void Append(string s)
    {
        int room = _options.MaxLength - _text.Length;   // what does not fit is dropped (a long paste is cut, not refused)
        if (room <= 0) return;
        if (s.Length > room) s = s[..room];
        _text += s;
        Changed();
        Refresh();
    }

    public void TypeText(string text)
    {
        string printable = new(text.Replace("\r\n", "\n").Where(c => !char.IsControl(c) || (c == '\n' && _options.Multiline)).ToArray());
        if (printable.Length > 0) Append(printable);
    }

    public void Backspace()
    {
        if (_text.Length == 0) return;
        _text = _text[..^1];
        Changed();
        Refresh();
    }

    /// <summary>The character a key types right now: shifted or not.</summary>
    private char TypedBy(Key key) => !_shift ? key.Ch : key.ShiftCh ?? char.ToUpperInvariant(key.Ch);

    private void Press(Key key)
    {
        switch (key.Kind)
        {
            case Kind.Char:
                Append(TypedBy(key).ToString());
                _shift = false;   // one-shot shift, like a phone keyboard
                break;
            case Kind.Space: Append(" "); break;
            case Kind.Newline: Append("\n"); break;
            case Kind.Backspace: Backspace(); break;
            case Kind.Clear: _text = ""; Changed(); break;
            case Kind.Shift: _shift = !_shift; break;
            case Kind.Done: Complete(null); break;
        }
    }

    private void Complete(Suggestion? picked, bool cancelled = false) => _tcs.TrySetResult(new KeyboardResult(_text, picked, cancelled));

    // ------------------------------------------------------------------ navigation

    private void MoveVertical(int dir)
    {
        int next = _row + dir;
        if (next < 0 || next >= _rows.Count) return;
        double x = _centers[_row][_col];
        _row = next;
        _col = Enumerable.Range(0, _centers[next].Length).MinBy(i => Math.Abs(_centers[next][i] - x));
    }

    private void MoveHorizontal(int dir)
    {
        int next = _col + dir;
        if (next < 0) return;
        if (next >= _rows[_row].Length)
        {   // off the right edge: hop into the suggestion list if there is one
            if (_suggestions.Count > 0) _zone = Zone.Suggestions;
            return;
        }
        _col = next;
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Up:
                if (_zone == Zone.Suggestions) _suggestionIndex = Math.Max(0, _suggestionIndex - 1); else MoveVertical(-1);
                break;
            case InputAction.Down:
                if (_zone == Zone.Suggestions) _suggestionIndex = Math.Min(_suggestions.Count - 1, _suggestionIndex + 1); else MoveVertical(1);
                break;
            case InputAction.Left:
                if (_zone == Zone.Suggestions) _zone = Zone.Keys; else MoveHorizontal(-1);
                break;
            case InputAction.Right:
                if (_zone == Zone.Keys) MoveHorizontal(1);
                break;
            case InputAction.Accept:
                if (_zone == Zone.Suggestions && _suggestions.Count > 0) Complete(_suggestions[_suggestionIndex]); else Press(CurrentKey);
                break;
            case InputAction.Search: Backspace(); break;          // X / Square
            case InputAction.Options: Append(" "); break;         // Y / Triangle
            case InputAction.PageLeft: _shift = !_shift; break;   // LB / L1
            case InputAction.Menu: Complete(null); break;
            case InputAction.Back: Complete(null, cancelled: true); break;
        }
        Refresh();
        return true;   // modal
    }
}
