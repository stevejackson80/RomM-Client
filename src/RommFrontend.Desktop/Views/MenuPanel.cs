using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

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
    private readonly ScrollViewer _scroll;
    private int _index;

    public Task<int> Result => _tcs.Task;

    /// <summary>The list of rows, which scrolls when the window is too short to show them all.</summary>
    internal ScrollViewer Scroller => _scroll;

    /// <summary>The row the highlight is on.</summary>
    internal Border HighlightedRow => _rows[_index];

    public MenuPanel(string title, IReadOnlyList<MenuEntry> items, string? footer, InputSource device)
    {
        _items = items;

        StackPanel list = new();
        for (int i = 0; i < items.Count; i++)
        {
            // A little air before the destructive item so it reads as a separate group.
            Border row = BuildRow(items[i], i, gap: items[i].Danger && i > 0);
            _rows.Add(row);
            list.Children.Add(row);
        }

        HintBar hints = new() { Margin = new Thickness(0, 14, 0, 0) };
        hints.Render([new("Choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);

        Grid layout = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        layout.Children.Add(new TextBlock { Text = title, FontSize = 40, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg });
        // On a short window the rows no longer fit above the hints at the bottom: the list scrolls (with the highlight kept in view)
        // instead of running underneath them.
        _scroll = new ScrollViewer
        {
            Content = list, Margin = new Thickness(0, 22, 0, 0),
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        Grid.SetRow(_scroll, 1);
        layout.Children.Add(_scroll);

        StackPanel bottom = new();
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
        IBrush color = entry.Danger ? Palette.Hex("#F85149") : Palette.Fg;
        TextBlock label = new() { Text = entry.Label, FontSize = 24, Foreground = color, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _labels.Add(label);
        _details.Add(null);

        DockPanel line = new();
        Avalonia.Controls.Control icon = entry.Leading ?? Icons.Make(entry.Icon, 24, color);
        icon.Margin = new Thickness(0, 0, 16, 0);
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        if (!string.IsNullOrEmpty(entry.Detail))
        {
            TextBlock detail = new()
            {
                Text = entry.Detail, FontSize = 15, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, MaxWidth = 460,
            };
            _details[^1] = detail;
            DockPanel.SetDock(detail, Dock.Right);
            line.Children.Add(detail);
        }
        line.Children.Add(label);

        Border row = new Border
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
        for (int i = 0; i < _rows.Count; i++)
        {
            bool on = i == _index;
            _rows[i].Background = on ? Palette.Accent : Brushes.Transparent;
            // Dark text on the accent bar; the danger item keeps its colour so it still reads as destructive.
            _labels[i].Foreground = on ? Brushes.Black : _items[i].Danger ? Palette.Hex("#F85149") : Palette.Fg;
            // The value beside a row (muted grey) would disappear on the accent bar, so it turns dark with the label.
            if (_details[i] is { } detail) detail.Foreground = on ? Brushes.Black : Palette.Muted;
        }
        _rows[_index].BringIntoView();
        if (_index == 0) _scroll.ScrollToHome();                      // the ends show the list's own margins too
        else if (_index == _rows.Count - 1) _scroll.ScrollToEnd();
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
