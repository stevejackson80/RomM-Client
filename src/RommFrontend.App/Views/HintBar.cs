using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using RommFrontend.Core.Input;

namespace RommFrontend.App.Views;

/// <summary>One footer entry: an action label and the button(s) that trigger it.</summary>
public sealed record Hint(string Label, params Glyph[] Buttons);

/// <summary>
/// Footer legend that shows the controls for whatever the player is using:
/// coloured A/B/X/Y for Xbox, Cross/Circle/Square/Triangle for PlayStation, keycaps for keyboard.
/// </summary>
public sealed class HintBar : ContentControl
{
    private const double Size = 26;

    private static readonly Brush Muted = Res("Muted");
    private static readonly Brush Fg = Res("Fg");
    private static readonly Brush KeyFill = Res("PanelHi");

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    private static Brush Hex(string c) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(c)!; b.Freeze(); return b; }

    public void Render(IReadOnlyList<Hint> hints, InputSource device)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hint in hints)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 30, 0) };
            foreach (var glyph in hint.Buttons)
            {
                var visual = Visual(ButtonLabels.Token(device, glyph));
                visual.Margin = new Thickness(0, 0, 4, 0);
                item.Children.Add(visual);
            }
            item.Children.Add(new TextBlock
            {
                Text = hint.Label, FontSize = 16, Foreground = Muted,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0),
            });
            row.Children.Add(item);
        }
        Content = row;
    }

    /// <summary>The icon (Xbox/PlayStation button or keycap) for a control on the given device.</summary>
    public static FrameworkElement ButtonVisual(InputSource device, Glyph glyph) => Visual(ButtonLabels.Token(device, glyph));

    /// <summary>Button/label content such as  ▶ Play [Enter]  with the real glyph instead of text in brackets.</summary>
    public static StackPanel Caption(string text, Glyph glyph, InputSource device, string? icon = null, double fontSize = 22, Brush? foreground = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        TextBlock Label(string s, Thickness margin)
        {
            var t = new TextBlock { Text = s, FontSize = fontSize, Margin = margin, VerticalAlignment = VerticalAlignment.Center };
            if (foreground != null) t.Foreground = foreground; // e.g. dark text on a light accent button
            return t;
        }
        if (icon != null) row.Children.Add(Label(icon, new Thickness(0, 0, 10, 0)));
        row.Children.Add(Label(text, new Thickness(0)));
        var visual = ButtonVisual(device, glyph);
        visual.Margin = new Thickness(12, 0, 0, 0);
        visual.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(visual);
        return row;
    }

    // ---------------------------------------------------------------- glyph visuals

    private static FrameworkElement Visual(string token) => token switch
    {
        "A" => Face("A", "#7DBE3F"),
        "B" => Face("B", "#E8463C"),
        "X" => Face("X", "#3E86E6"),
        "Y" => Face("Y", "#F4BC1C"),
        "Cross" => PlayStation(c => { c.Children.Add(Line(8.5, 8.5, 17.5, 17.5, "#6FA8FF")); c.Children.Add(Line(17.5, 8.5, 8.5, 17.5, "#6FA8FF")); }),
        "Circle" => PlayStation(c => c.Children.Add(new Ellipse { Width = 11, Height = 11, Stroke = Hex("#FF6B6B"), StrokeThickness = 2.4, Margin = new Thickness(7.5, 7.5, 0, 0) })),
        "Square" => PlayStation(c => c.Children.Add(new Rectangle { Width = 10.5, Height = 10.5, Stroke = Hex("#E58BC1"), StrokeThickness = 2.4, RadiusX = 1, RadiusY = 1, Margin = new Thickness(7.7, 7.7, 0, 0) })),
        "Triangle" => PlayStation(c => c.Children.Add(new Polygon
        {
            Points = [new Point(13, 6.5), new Point(19.5, 18), new Point(6.5, 18)],
            Stroke = Hex("#4CC38A"), StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round,
        })),
        "LB" or "RB" or "L1" or "R1" or "RT" or "R2" => Pill(token, 36),
        "Menu" => Round("≡"),
        "Options" => Pill("OPTIONS", 66, fontSize: 10.5),
        "DPad" => DPad(),
        "Arrows" => Keycap("← ↑ ↓ →"),
        _ => Keycap(token),
    };

    private static FrameworkElement Face(string letter, string color) => new Grid
    {
        Width = Size, Height = Size,
        Children =
        {
            new Ellipse { Fill = Hex(color) },
            new TextBlock
            {
                Text = letter, FontWeight = FontWeights.Bold, FontSize = 15, Foreground = Hex("#10141A"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        },
    };

    private static Line Line(double x1, double y1, double x2, double y2, string color) => new()
    {
        X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = Hex(color), StrokeThickness = 2.4,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
    };

    /// <summary>Dark disc with a coloured symbol, like the face buttons on a PlayStation pad.</summary>
    private static FrameworkElement PlayStation(Action<Canvas> draw)
    {
        var canvas = new Canvas { Width = Size, Height = Size };
        draw(canvas);
        return new Grid
        {
            Width = Size, Height = Size,
            Children = { new Ellipse { Fill = Hex("#1F2530"), Stroke = Hex("#47506A"), StrokeThickness = 1 }, canvas },
        };
    }

    private static FrameworkElement Round(string text) => new Grid
    {
        Width = Size, Height = Size,
        Children =
        {
            new Ellipse { Fill = KeyFill, Stroke = Muted, StrokeThickness = 1 },
            new TextBlock { Text = text, FontSize = 16, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static FrameworkElement Pill(string text, double width, double fontSize = 13) => new Border
    {
        Width = width, Height = 22, CornerRadius = new CornerRadius(11),
        Background = KeyFill, BorderBrush = Muted, BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = text, FontSize = fontSize, FontWeight = FontWeights.SemiBold, Foreground = Fg,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static FrameworkElement Keycap(string text) => new Border
    {
        MinWidth = 26, Height = 24, CornerRadius = new CornerRadius(5),
        Background = KeyFill, BorderBrush = Muted, BorderThickness = new Thickness(1, 1, 1, 2),
        Padding = new Thickness(8, 0, 8, 0),
        Child = new TextBlock
        {
            Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Fg,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static FrameworkElement DPad() => new Path
    {
        Width = Size, Height = Size, Stretch = Stretch.Uniform,
        Data = Geometry.Parse("M9,1 H17 V9 H25 V17 H17 V25 H9 V17 H1 V9 H9 Z"),
        Fill = Hex("#C9D1D9"), StrokeLineJoin = PenLineJoin.Round, Stroke = Hex("#C9D1D9"), StrokeThickness = 1.5,
    };
}
