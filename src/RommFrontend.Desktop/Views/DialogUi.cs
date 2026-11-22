using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>Small pieces the dialogs share: text, buttons and spacing.</summary>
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
        foreach (string? state in new[] { "PointerOver", "Pressed" })
        {
            b.Resources["ButtonBackground" + state] = background;
            b.Resources["ButtonForeground" + state] = foreground;
            b.Resources["ButtonBorderBrush" + state] = Brushes.Transparent;
        }
    }

    public static Button PlainButton(string text, Action click)
    {
        Button b = new()
        {
            Content = text, FontSize = 22, Padding = new Thickness(28, 10), Background = Palette.PanelHi, Foreground = Palette.Fg,
            Focusable = false, Margin = new Thickness(12, 0, 0, 0),
        };
        b.Click += (_, _) => click();
        return b;
    }
}
