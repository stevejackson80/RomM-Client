using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace RommFrontend.Desktop.Ui;

/// <summary>The app's dark look: colours, and small builders for the pieces every page uses.</summary>
internal static class Palette
{
    public static readonly Color BgColor = Color.Parse("#0E1117");
    public static readonly IBrush Bg = new SolidColorBrush(BgColor);
    public static readonly IBrush Panel = new SolidColorBrush(Color.Parse("#161B22"));
    public static readonly IBrush PanelHi = new SolidColorBrush(Color.Parse("#21262D"));
    public static readonly Color AccentColor = Color.Parse("#58A6FF");
    public static readonly IBrush Accent = new SolidColorBrush(AccentColor);
    public static readonly IBrush Fg = new SolidColorBrush(Color.Parse("#E6EDF3"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#8B949E"));
    public static readonly IBrush Scrim = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
    public static readonly IBrush Dark = new SolidColorBrush(Color.FromArgb(0x2E, 0, 0, 0));

    public static IBrush Brush(Color c) => new SolidColorBrush(c);

    public static IBrush Hex(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    public static TextBlock Text(string text, double size = 14, bool bold = false, IBrush? brush = null) => new()
    {
        Text = text, FontSize = size, Foreground = brush ?? Fg,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
    };

    /// <summary>A rounded label such as "USA" or "2 MB".</summary>
    public static Border Chip(string text, double size = 14, IBrush? textBrush = null, IBrush? background = null) => new()
    {
        Background = background ?? PanelHi, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 4),
        Margin = new Thickness(0, 0, 8, 8),
        Child = new TextBlock { Text = text, FontSize = size, Foreground = textBrush ?? Fg },
    };

    /// <summary>The soft glow behind a page, tinted by an accent colour.</summary>
    public static IBrush Glow(Color accent, byte alpha = 0x58) => new RadialGradientBrush
    {
        Center = new RelativePoint(0.88, 0, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.88, 0, RelativeUnit.Relative),
        RadiusX = RelativeScalar.Parse("105%"), RadiusY = RelativeScalar.Parse("120%"),
        GradientStops =
        {
            new GradientStop(WithAlpha(accent, alpha), 0),
            new GradientStop(Color.FromArgb(0, BgColor.R, BgColor.G, BgColor.B), 1),
        },
    };

    /// <summary>The tinted detail panel: accent at the top fading into the panel colour.</summary>
    public static IBrush HeroFill(Color accent, byte alpha = 0x90)
    {
        Color panel = ((SolidColorBrush)Panel).Color;
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(accent, alpha), 0), new GradientStop(panel, 0.6), new GradientStop(panel, 1) },
        };
    }

    public static Color ParseAccent(string hex) => Color.Parse(hex);

    /// <summary>Black or white text, whichever reads better on the given colour.</summary>
    public static IBrush TextOn(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 150 ? Brushes.Black : Brushes.White;
}

/// <summary>
/// Simple stroked icons drawn from path data, so they look the same on every system
/// (the Windows build used a symbol font that doesn't exist elsewhere).
/// </summary>
internal static class Icons
{
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["home"] = "M3,12 L12,3 L21,12 M5,10 V20 H10 V14 H14 V20 H19 V10",
        ["platforms"] = "M7,8 H17 A5,5 0 0 1 22,13 V14 A3,3 0 0 1 16,16 L15,15 H9 L8,16 A3,3 0 0 1 2,14 V13 A5,5 0 0 1 7,8 Z M7,10.5 V13.5 M5.5,12 H8.5 M16,11 V11.1 M18,13 V13.1",
        ["collections"] = "M5,4 V20 M10,4 V20 M14.5,5 L19.5,19",
        ["search"] = "M10,4 A6,6 0 1 1 10,16 A6,6 0 1 1 10,4 M15,15 L20,20",
        ["menu"] = "M4,7 H20 M4,12 H20 M4,17 H20",
        // Both arcs lie on one circle centred on (12,12), and the drawing spans exactly 3..21 both ways, so it is a square about its own
        // centre: stretched into its box it stays centred there, and it turns without wobbling.
        ["sync"] = "M3,12 A9,9 0 0 1 19.48,7 M19.5,3 V7 H15.5 M21,12 A9,9 0 0 1 4.52,17 M4.5,21 V17 H8.5",
        ["server"] = "M4,6 H20 V10 H4 Z M4,14 H20 V18 H4 Z M7,8 V8.1 M7,16 V16.1",
        ["fullscreen"] = "M4,9 V4 H9 M15,4 H20 V9 M20,15 V20 H15 M9,20 H4 V15",
        ["music"] = "M9,18 V6 L19,4 V16 M9,18 A3,3 0 1 1 3,18 A3,3 0 1 1 9,18 M19,16 A3,3 0 1 1 13,16 A3,3 0 1 1 19,16",
        ["power"] = "M12,3 V12 M7,6 A8,8 0 1 0 17,6",
        ["user"] = "M12,4 A4,4 0 1 1 12,12 A4,4 0 1 1 12,4 M4,20 A8,6 0 0 1 20,20",
        ["plus"] = "M12,5 V19 M5,12 H19",
        ["check"] = "M5,12 L10,17 L19,7",
        ["back"] = "M20,12 H4 M10,6 L4,12 L10,18",
        ["status"] = "M12,3 L14.5,9 L21,9.5 L16,14 L17.5,20.5 L12,17 L6.5,20.5 L8,14 L3,9.5 L9.5,9 Z",
        ["info"] = "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 M12,11 V16.5 M12,7.6 V7.7",
        ["progress"] = "M4,12 A8,8 0 1 0 12,4 M12,4 V12 H16",
        ["flag"] = "M6,21 V4 M6,5 H18 L15,9 L18,13 H6",
        ["play"] = "M8,5 L19,12 L8,19 Z",
        ["download"] = "M12,4 V15 M7,11 L12,16 L17,11 M5,20 H19",
        ["chip"] = "M8,8 H16 V16 H8 Z M10,3 V8 M14,3 V8 M10,16 V21 M14,16 V21 M3,10 H8 M3,14 H8 M16,10 H21 M16,14 H21",
        ["pause"] = "M8,5 V19 M16,5 V19",
        ["volume"] = "M4,9 H8 L13,5 V19 L8,15 H4 Z M16,9 A4,4 0 0 1 16,15 M18.5,6.5 A8,8 0 0 1 18.5,17.5",
    };

    public static Control Make(string name, double size, IBrush? brush = null, double stroke = 2) => new Path
    {
        Data = Geometry.Parse(Paths.TryGetValue(name, out string? d) ? d : Paths["status"]),
        Stroke = brush ?? Palette.Fg, StrokeThickness = stroke,
        StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        Width = size, Height = size, Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
}
