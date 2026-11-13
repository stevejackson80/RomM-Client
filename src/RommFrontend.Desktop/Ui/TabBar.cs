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

    /// <summary>The player clicked the signed-in account at the right of the bar.</summary>
    public event Action? AccountClicked;

    private string _accountLabel = "";
    private string? _accountPicture;

    /// <summary>Shows who is signed in (name and picture file, if there is one) beside the menu button.</summary>
    public void SetAccount(string label, string? pictureFile)
    {
        _accountLabel = label;
        _accountPicture = pictureFile;
        Render();
    }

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
            VerticalAlignment = VerticalAlignment.Center,
            Child = HintBar.Caption("Menu", Glyph.Menu, _device, icon: "☰", fontSize: 18),
        }.Hand();
        menu.PointerReleased += (_, _) => MenuClicked?.Invoke();
        DockPanel.SetDock(menu, Dock.Right);
        row.Children.Add(menu);

        if (_accountLabel.Length > 0)
        {
            var who = new Border
            {
                Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(10, 4, 16, 4), CornerRadius = new CornerRadius(22),
                Background = Palette.PanelHi, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new AvatarView(_accountLabel, _accountPicture, 32),
                        new TextBlock { Text = _accountLabel, FontSize = 17, Foreground = Palette.Fg, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            }.Hand();
            who.PointerReleased += (_, _) => AccountClicked?.Invoke();
            DockPanel.SetDock(who, Dock.Right);
            row.Children.Add(who);
        }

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
                Background = on ? Palette.PanelHi : Brushes.Transparent,
                BorderThickness = new Thickness(2.5), BorderBrush = ring ? Palette.Accent : Brushes.Transparent,
                Child = content,
            }.Hand();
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
