using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;
using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>One footer entry: an action label and the button(s) that trigger it.</summary>
public sealed record Hint(string Label, params Glyph[] Buttons);

/// <summary>
/// Footer legend showing the controls for whatever the player is using: coloured A/B/X/Y for Xbox,
/// Cross/Circle/Square/Triangle for PlayStation, keycaps for keyboard.
/// </summary>
public sealed class HintBar : ContentControl
{
    private const double Size = 26;

    public void Render(IReadOnlyList<Hint> hints, InputSource device)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal };
        foreach (Hint hint in hints)
        {
            StackPanel item = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 30, 0) };
            foreach (Glyph glyph in hint.Buttons)
            {
                Control visual = ButtonVisual(device, glyph);
                visual.Margin = new Thickness(0, 0, 4, 0);
                item.Children.Add(visual);
            }
            item.Children.Add(new TextBlock
            {
                Text = hint.Label, FontSize = 16, Foreground = Palette.Muted,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0),
            });
            row.Children.Add(item);
        }
        Content = row;
    }

    /// <summary>The icon (Xbox/PlayStation button or keycap) for a control on the given device.</summary>
    public static Control ButtonVisual(InputSource device, Glyph glyph) => Visual(ButtonLabels.Token(device, glyph));

    /// <summary>The picture for a face button of the player's pad in its own style (the red B, A or circle...), or null for a control drawn as text.</summary>
    public static Control? PadVisual(InputSource style, RommFrontend.Core.Controllers.PadControl control) =>
        RommFrontend.Core.Controllers.PadGlyphs.FaceToken(style, control) is { } token ? Visual(token) : null;

    /// <summary>
    /// One of the two buttons held together to close a game from the pad (Xbox: View and Menu; PlayStation: Share and Options; Nintendo:
    /// minus and plus), drawn as the button looks. With the keyboard or mouse in use the pad is shown as an Xbox one.
    /// </summary>
    public static Control QuitButton(InputSource device, bool second) =>
        Visual((device == InputSource.KeyboardMouse ? InputSource.Xbox : device, second) switch
        {
            (InputSource.PlayStation, false) => "Share", (InputSource.PlayStation, true) => "Options",
            (InputSource.Nintendo, false) => "Minus", (InputSource.Nintendo, true) => "Plus",
            (_, false) => "View", _ => "Menu",
        });

    /// <summary>Button/label content such as "Play [Enter]" with the real glyph instead of text in brackets.</summary>
    public static StackPanel Caption(string text, Glyph glyph, InputSource device, string? icon = null, double fontSize = 22, IBrush? foreground = null, Control? iconControl = null)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal };
        TextBlock Label(string s, Thickness margin) => new()
        {
            Text = s, FontSize = fontSize, Margin = margin, VerticalAlignment = VerticalAlignment.Center,
            Foreground = foreground ?? Palette.Fg,
        };
        if (iconControl != null)
        {
            iconControl.Margin = new Thickness(0, 0, 10, 0);
            iconControl.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(iconControl);   // a drawn icon, for symbols that some systems' fonts don't have
        }
        else if (icon != null) row.Children.Add(Label(icon, new Thickness(0, 0, 10, 0)));
        row.Children.Add(Label(text, new Thickness(0)));
        Control visual = ButtonVisual(device, glyph);
        visual.Margin = new Thickness(12, 0, 0, 0);
        visual.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(visual);
        return row;
    }

    // ---------------------------------------------------------------- glyph visuals

    private static Control Visual(string token) => token switch
    {
        "A" => Face("A", "#7DBE3F"),
        "B" => Face("B", "#E8463C"),
        "X" => Face("X", "#3E86E6"),
        "Y" => Face("Y", "#F4BC1C"),
        "NA" => Face("A", "#E8463C"),       // a Nintendo pad: A is on the right, B at the bottom, X at the top, Y on the left
        "NB" => Face("B", "#F4BC1C"),
        "NX" => Face("X", "#3E86E6"),
        "NY" => Face("Y", "#7DBE3F"),
        "Cross" => PlayStation(c =>
        {
            c.Children.Add(Stroke(8.5, 8.5, 17.5, 17.5, "#6FA8FF"));
            c.Children.Add(Stroke(17.5, 8.5, 8.5, 17.5, "#6FA8FF"));
        }),
        "Circle" => PlayStation(c => c.Children.Add(Place(new Ellipse { Width = 11, Height = 11, Stroke = Palette.Hex("#FF6B6B"), StrokeThickness = 2.4 }, 7.5, 7.5))),
        "Square" => PlayStation(c => c.Children.Add(Place(new Rectangle { Width = 10.5, Height = 10.5, Stroke = Palette.Hex("#E58BC1"), StrokeThickness = 2.4, RadiusX = 1, RadiusY = 1 }, 7.7, 7.7))),
        "Triangle" => PlayStation(c => c.Children.Add(new Polygon
        {
            Points = [new Point(13, 6.5), new Point(19.5, 18), new Point(6.5, 18)],
            Stroke = Palette.Hex("#4CC38A"), StrokeThickness = 2.4, StrokeJoin = PenLineJoin.Round,
        })),
        "LB" or "RB" or "L1" or "R1" or "RT" or "R2" or "L" or "R" or "ZL" or "ZR" => Pill(token, 36),
        "View" => RoundPath("M8,9 H18 V17 H8 Z M6,13 V7 H16"),   // an Xbox pad's View button: two overlapping screens
        "Share" => Pill("SHARE", 60, fontSize: 10.5),
        "Plus" => Round("+"),
        "Minus" => Round("−"),
        "Menu" => Round("≡"),
        "Options" => Pill("OPTIONS", 66, fontSize: 10.5),
        "DPad" => DPad(),
        "Arrows" => Keycap("← ↑ ↓ →"),
        _ => Keycap(token),
    };

    private static T Place<T>(T shape, double left, double top) where T : Control
    {
        Canvas.SetLeft(shape, left);
        Canvas.SetTop(shape, top);
        return shape;
    }

    private static Control Face(string letter, string color) => new Grid
    {
        Width = Size, Height = Size,
        Children =
        {
            new Ellipse { Fill = Palette.Hex(color) },
            new TextBlock
            {
                Text = letter, FontWeight = FontWeight.Bold, FontSize = 15, Foreground = Palette.Hex("#10141A"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        },
    };

    private static Line Stroke(double x1, double y1, double x2, double y2, string color) => new()
    {
        StartPoint = new Point(x1, y1), EndPoint = new Point(x2, y2), Stroke = Palette.Hex(color), StrokeThickness = 2.4,
        StrokeLineCap = PenLineCap.Round,
    };

    /// <summary>Dark disc with a coloured symbol, like the face buttons on a PlayStation pad.</summary>
    private static Control PlayStation(Action<Canvas> draw)
    {
        Canvas canvas = new() { Width = Size, Height = Size };
        draw(canvas);
        return new Grid
        {
            Width = Size, Height = Size,
            Children = { new Ellipse { Fill = Palette.Hex("#1F2530"), Stroke = Palette.Hex("#47506A"), StrokeThickness = 1 }, canvas },
        };
    }

    private static Control Round(string text) => new Grid
    {
        Width = Size, Height = Size,
        Children =
        {
            new Ellipse { Fill = Palette.PanelHi, Stroke = Palette.Muted, StrokeThickness = 1 },
            new TextBlock { Text = text, FontSize = 16, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static Control RoundPath(string data) => new Grid
    {
        Width = Size, Height = Size,
        Children =
        {
            new Ellipse { Fill = Palette.PanelHi, Stroke = Palette.Muted, StrokeThickness = 1 },
            new Path { Data = Geometry.Parse(data), Stroke = Palette.Fg, StrokeThickness = 1.6, StrokeJoin = PenLineJoin.Round, Width = 14, Height = 14, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        },
    };

    private static Control Pill(string text, double width, double fontSize = 13) => new Border
    {
        Width = width, Height = 22, CornerRadius = new CornerRadius(11),
        Background = Palette.PanelHi, BorderBrush = Palette.Muted, BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = text, FontSize = fontSize, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static Control Keycap(string text) => new Border
    {
        MinWidth = 26, Height = 24, CornerRadius = new CornerRadius(5),
        Background = Palette.PanelHi, BorderBrush = Palette.Muted, BorderThickness = new Thickness(1, 1, 1, 2),
        Padding = new Thickness(8, 0, 8, 0),
        Child = new TextBlock
        {
            Text = text, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private static Control DPad() => new Path
    {
        Width = Size, Height = Size, Stretch = Stretch.Uniform,
        Data = Geometry.Parse("M9,1 H17 V9 H25 V17 H17 V25 H9 V17 H1 V9 H9 Z"),
        Fill = Palette.Hex("#C9D1D9"), StrokeJoin = PenLineJoin.Round, Stroke = Palette.Hex("#C9D1D9"), StrokeThickness = 1.5,
    };
}
