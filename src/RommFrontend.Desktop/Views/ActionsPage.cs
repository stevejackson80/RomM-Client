using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One line of an <see cref="ActionsPage"/>: what it is called, the value beside it, and what choosing it does.</summary>
/// <param name="Detail">The value shown at the right; asked for again every time the page is shown or something was done, so it stays true.</param>
/// <param name="Run">What happens when it is chosen; the page is redrawn afterwards.</param>
public sealed record PageRow(string Icon, string Label, Func<string?>? Detail, Func<Task> Run, bool Danger = false, Control? Leading = null);

/// <summary>A heading and the rows under it. A null heading draws no title (just a gap).</summary>
public sealed record PageSection(string? Title, IReadOnlyList<PageRow> Rows);

/// <summary>
/// A page of the top bar made of sections of rows (Library, Emulators, Settings, About): the main menu's items, grouped by what they
/// are for. Up and down move, accept does the row, and up from the first row reaches the tab bar. The rows are built again each time
/// the page is shown, so values such as "Last: 21 Nov 00:03" are never stale.
/// </summary>
public sealed class ActionsPage : UserControl, IView
{
    private readonly string _title;
    private readonly string? _subtitle;
    private readonly Func<IReadOnlyList<PageSection>> _build;
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll;
    private readonly List<(Border Row, TextBlock Label, TextBlock? Detail, PageRow Source)> _rows = [];
    private int _index;
    private bool _busy;
    private readonly Action? _back;   // a page opened on top of another goes back; a main page leaves Back to the main window

    public IReadOnlyList<Hint> Hints { get; }

    /// <summary>The number of rows (tests).</summary>
    internal int RowCount => _rows.Count;

    /// <summary>The label of the highlighted row (tests).</summary>
    internal string? HighlightedLabel => _index >= 0 && _index < _rows.Count ? _rows[_index].Source.Label : null;

    /// <summary>The labels of every row, in order (tests).</summary>
    internal IReadOnlyList<string> Labels => _rows.Select(r => r.Source.Label).ToList();

    public ActionsPage(string title, string? subtitle, Func<IReadOnlyList<PageSection>> build, Action? back = null)
    {
        _back = back;
        Hints = back is null
            ? [new("Move", Glyph.Move), new("Select", Glyph.Confirm), new("Page", Glyph.PageLeft, Glyph.PageRight), new("Home", Glyph.Back)]
            : [new("Move", Glyph.Move), new("Select", Glyph.Confirm), new("Back", Glyph.Back)];
        _title = title;
        _subtitle = subtitle;
        _build = build;
        _scroll = new ScrollViewer
        {
            Content = _list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 14, 0, 0),
        };
        Grid layout = new() { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(48, 18, 48, 8) };
        StackPanel head = new();
        head.Children.Add(new TextBlock { Text = title, FontSize = 38, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg });
        if (!string.IsNullOrEmpty(subtitle))
            head.Children.Add(new TextBlock { Text = subtitle, FontSize = 16, Foreground = Palette.Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        layout.Children.Add(head);
        Grid.SetRow(_scroll, 1);
        layout.Children.Add(_scroll);
        Content = new Border { MinWidth = 900, MaxWidth = 1100, HorizontalAlignment = HorizontalAlignment.Left, Child = layout };
        Rebuild();
    }

    public void OnShown() => Rebuild();

    /// <summary>Draws the rows again from the current values, keeping the highlight where it was.</summary>
    internal void Rebuild()
    {
        _list.Children.Clear();
        _rows.Clear();
        foreach (PageSection section in _build())
        {
            if (section.Rows.Count == 0) continue;
            if (section.Title is { Length: > 0 } heading)
                _list.Children.Add(new TextBlock
                {
                    Text = heading.ToUpperInvariant(), FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Muted,
                    Margin = new Thickness(18, _list.Children.Count == 0 ? 6 : 26, 0, 4),
                });
            else if (_list.Children.Count > 0) _list.Children.Add(new Border { Height = 18 });
            foreach (PageRow row in section.Rows) AddRow(row);
        }
        _index = Math.Clamp(_index, 0, Math.Max(0, _rows.Count - 1));
        Highlight();
    }

    private void AddRow(PageRow source)
    {
        int index = _rows.Count;
        IBrush color = source.Danger ? Palette.Hex("#F85149") : Palette.Fg;
        TextBlock label = new() { Text = source.Label, FontSize = 22, Foreground = color, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        DockPanel line = new();
        Control icon = source.Leading ?? Icons.Make(source.Icon, 24, color);
        icon.Margin = new Thickness(0, 0, 16, 0);
        DockPanel.SetDock(icon, Dock.Left);
        line.Children.Add(icon);
        TextBlock? detail = null;
        if (source.Detail?.Invoke() is { Length: > 0 } text)
        {
            detail = new TextBlock
            {
                Text = text, FontSize = 15, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, MaxWidth = 520,
            };
            DockPanel.SetDock(detail, Dock.Right);
            line.Children.Add(detail);
        }
        line.Children.Add(label);
        Border row = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 12), Margin = new Thickness(0, 2),
            Background = Brushes.Transparent, Child = line,
        }.Hand();
        row.PointerMoved += (_, _) => { if (_index != index) { _index = index; Highlight(); } };
        row.PointerReleased += (_, _) => { _index = index; Highlight(); _ = RunAsync(); };
        _list.Children.Add(row);
        _rows.Add((row, label, detail, source));
    }

    private void Highlight()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            bool on = i == _index;
            (Border? row, TextBlock? label, TextBlock? detail, PageRow? source) = _rows[i];
            row.Background = on ? Palette.Accent : Brushes.Transparent;
            label.Foreground = on ? Brushes.Black : source.Danger ? Palette.Hex("#F85149") : Palette.Fg;
            if (detail is not null) detail.Foreground = on ? Brushes.Black : Palette.Muted;
        }
        if (_index >= 0 && _index < _rows.Count) _rows[_index].Row.BringIntoView();
        if (_index == 0) _scroll.ScrollToHome();
    }

    private async Task RunAsync()
    {
        if (_busy || _index < 0 || _index >= _rows.Count) return;
        _busy = true;
        try { await _rows[_index].Source.Run(); }
        finally
        {
            _busy = false;
            Dispatcher.UIThread.Post(Rebuild);   // values (and which rows exist) may have changed
        }
    }

    public bool Handle(InputAction action)
    {
        if (_rows.Count == 0)
        {
            if (action != InputAction.Back || _back is null) return false;
            _back();
            return true;
        }
        switch (action)
        {
            case InputAction.Up:
                if (_index == 0) return false;   // up from the first row reaches the tab bar
                _index--; Highlight(); return true;
            case InputAction.Down:
                if (_index < _rows.Count - 1) { _index++; Highlight(); }
                return true;
            case InputAction.Accept: _ = RunAsync(); return true;
            case InputAction.Back when _back is not null: _back(); return true;
        }
        return false;   // the shoulder buttons, Back and Menu belong to the main window
    }
}
