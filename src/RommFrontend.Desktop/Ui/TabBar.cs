using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>
/// The strip of main pages across the top: Home, Platforms, Collections and Search. The shoulder buttons (or Ctrl+Tab) move
/// between them; moving up from the top of a page puts the highlight on the bar itself.
/// </summary>
public sealed class TabBar : Border
{
    public static readonly (string Name, string Icon)[] Pages =
    [
        ("Home", "home"),
        ("Platforms", "platforms"),
        ("Collections", "collections"),
        ("Search", "search"),
    ];

    private int _selected;
    private bool _focused;
    private InputSource _device = InputSource.KeyboardMouse;

    /// <summary>The player clicked a page (index into <see cref="Pages"/>).</summary>
    public event Action<int>? PageClicked;

    /// <summary>The player clicked the menu button.</summary>
    public event Action? MenuClicked;

    public TabBar()
    {
        Padding = new Thickness(48, 16, 48, 4);
        Render();
    }

    public void Set(int selected, bool focused, InputSource device)
    {
        if (_selected == selected && _focused == focused && _device == device) return;
        _selected = selected;
        _focused = focused;
        _device = device;
        Render();
    }

    private void Render()
    {
        var row = new DockPanel();

        var menu = new Border
        {
            Background = Palette.PanelHi, CornerRadius = new CornerRadius(20), Padding = new Thickness(18, 8, 18, 8),
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = HintBar.Caption("Menu", Glyph.Menu, _device, icon: "☰", fontSize: 18),
        };
        menu.PointerReleased += (_, _) => MenuClicked?.Invoke();
        DockPanel.SetDock(menu, Dock.Right);
        row.Children.Add(menu);

        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        if (_device != InputSource.KeyboardMouse) tabs.Children.Add(Shoulder(Glyph.PageLeft, new Thickness(0, 0, 14, 0)));

        for (var i = 0; i < Pages.Length; i++)
        {
            var index = i;
            var on = i == _selected;
            var ring = on && _focused;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Icons.Make(Pages[i].Icon, 20, on ? Palette.Accent : Palette.Muted, 1.8));
            content.Children.Add(new TextBlock
            {
                Text = Pages[i].Name, FontSize = 20, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal,
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Foreground = on ? Palette.Fg : Palette.Muted,
            });
            var pill = new Border
            {
                CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 8, 20, 8), Margin = new Thickness(0, 0, 8, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = on ? Palette.PanelHi : Brushes.Transparent,
                BorderThickness = new Thickness(2.5), BorderBrush = ring ? Palette.Accent : Brushes.Transparent,
                Child = content,
            };
            pill.PointerReleased += (_, _) => PageClicked?.Invoke(index);
            tabs.Children.Add(pill);
        }

        if (_device != InputSource.KeyboardMouse) tabs.Children.Add(Shoulder(Glyph.PageRight, new Thickness(6, 0, 0, 0)));
        row.Children.Add(tabs);
        Child = row;
    }

    private Control Shoulder(Glyph glyph, Thickness margin)
    {
        var v = HintBar.ButtonVisual(_device, glyph);
        v.Margin = margin;
        v.VerticalAlignment = VerticalAlignment.Center;
        return v;
    }
}
