using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using RommFrontend.App.Input;
using RommFrontend.Core.Input;

namespace RommFrontend.App.Views;

/// <summary>One row in a <see cref="MenuPanel"/>. <paramref name="Icon"/> is a Segoe Fluent/MDL2 glyph.</summary>
public sealed record MenuEntry(string Icon, string Label, string? Detail = null, bool Danger = false);

/// <summary>
/// A real menu: a full-height panel that slides in from the right with a vertical list of items,
/// instead of a message popup with a row of buttons. Completes with the chosen index, or -1 if closed.
/// </summary>
public sealed class MenuPanel : ContentControl, IInputHandler
{
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly IReadOnlyList<MenuEntry> _items;
    private readonly List<Border> _rows = new();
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
        hints.Render(
        [
            new("Choose", Glyph.Move),
            new("Select", Glyph.Confirm),
            new("Close", Glyph.Back),
        ], device);

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = title, FontSize = 40, FontWeight = FontWeights.SemiBold });
        layout.Children.Add(header);

        Grid.SetRow(list, 1);
        layout.Children.Add(list);

        var bottom = new StackPanel();
        if (!string.IsNullOrEmpty(footer))
            bottom.Children.Add(new TextBlock { Text = footer, FontSize = 15, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap });
        bottom.Children.Add(hints);
        Grid.SetRow(bottom, 2);
        layout.Children.Add(bottom);

        var slide = new TranslateTransform(60, 0);
        var panel = new Border
        {
            Width = 560,
            Background = Res("Panel"),
            BorderBrush = Res("Accent"),
            BorderThickness = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(36, 36, 36, 28),
            Child = layout,
            RenderTransform = slide,
            Opacity = 0,
        };
        Content = panel;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        // Short slide-and-fade so it feels like a menu opening rather than a dialog appearing.
        Loaded += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(60, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        };

        Refresh();
    }

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);

    private Border BuildRow(MenuEntry item, int index, bool gap)
    {
        var icon = new TextBlock
        {
            Text = item.Icon, FontFamily = IconFont, FontSize = 24, Width = 44,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var label = new TextBlock { Text = item.Label, FontSize = 24, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var detail = new TextBlock
        {
            Text = item.Detail ?? "", FontSize = 15, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 200,
        };
        DockPanel.SetDock(detail, Dock.Right);
        var dock = new DockPanel();
        dock.Children.Add(detail);
        dock.Children.Add(icon);
        dock.Children.Add(label);

        var row = new Border
        {
            Child = dock, Height = 64, Padding = new Thickness(16, 0, 16, 0), CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, gap ? 22 : 0, 0, 6), Cursor = System.Windows.Input.Cursors.Hand,
            Tag = (icon, label, detail),
        };
        row.MouseEnter += (_, _) => { _index = index; Refresh(); };
        row.MouseLeftButtonUp += (_, _) => _tcs.TrySetResult(index);
        return row;
    }

    private void Refresh()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var selected = i == _index;
            var item = _items[i];
            var (icon, label, detail) = ((TextBlock, TextBlock, TextBlock))_rows[i].Tag;

            _rows[i].Background = selected
                ? (item.Danger ? new SolidColorBrush(Color.FromRgb(0xF8, 0x51, 0x49)) : Res("Accent"))
                : Brushes.Transparent;

            var normal = item.Danger ? new SolidColorBrush(Color.FromRgb(0xFF, 0x7B, 0x72)) : Res("Fg");
            icon.Foreground = label.Foreground = selected ? Brushes.Black : normal;
            detail.Foreground = selected ? Brushes.Black : Res("Muted");
        }
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Up: _index = Math.Max(0, _index - 1); break;
            case InputAction.Down: _index = Math.Min(_items.Count - 1, _index + 1); break;
            case InputAction.Accept: _tcs.TrySetResult(_index); break;
            case InputAction.Back or InputAction.Menu: _tcs.TrySetResult(-1); break;
        }
        Refresh();
        return true; // modal
    }
}
