using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Input;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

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
        StackPanel stack = new() { Width = 780 };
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

        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        _buttons = options.Select((o, i) =>
        {
            Button b = DialogUi.PlainButton(o, () => _tcs.TrySetResult(i));
            b.PointerMoved += (_, _) => { if (_index != i) { _index = i; Highlight(); } };   // real movement only (see MenuPanel)
            row.Children.Add(b);
            return b;
        }).ToArray();
        stack.Children.Add(row);
        HintBar legend = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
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
        StackPanel panel = new() { Margin = new Thickness(0, 0, 8, 0) };
        for (int i = 0; i < notes.Count; i++)
        {
            NoteBlock block = notes[i];
            NoteKind? previous = i > 0 ? notes[i - 1].Kind : (RommFrontend.Core.Updates.NoteKind?)null;
            bool isListItem = block.Kind is RommFrontend.Core.Updates.NoteKind.Bullet or RommFrontend.Core.Updates.NoteKind.SubBullet;
            bool previousIsListItem = previous is RommFrontend.Core.Updates.NoteKind.Bullet or RommFrontend.Core.Updates.NoteKind.SubBullet;
            int top = i == 0 ? 0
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
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(indent, 0, 0, 0) };
        TextBlock dot = Note("\u2022", 18, FontWeight.Normal, Palette.Muted);
        dot.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(dot);
        TextBlock body = Note(text, 18, FontWeight.Normal, Palette.Fg);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }

    private void Highlight()
    {
        for (int i = 0; i < _buttons.Length; i++)
        {
            DialogUi.Paint(_buttons[i], i == _index ? Palette.Accent : Palette.PanelHi, i == _index ? Brushes.Black : Palette.Fg);
        }
    }

    private void ScrollBy(double pixels)
    {
        double max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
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
