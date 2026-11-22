using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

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
