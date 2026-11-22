using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RommFrontend.Desktop.Ui;

/// <summary>A round profile picture: the account's picture from the server, or its first letter on a colour when there is none.</summary>
internal sealed class AvatarView : Border
{
    private static readonly string[] Colors = ["#58A6FF", "#BC8CFF", "#3FB950", "#F0883E", "#F778BA", "#D29922", "#39C5CF", "#FF7B72"];

    public AvatarView(string label, string? pictureFile, double size)
    {
        Width = Height = size;
        CornerRadius = new CornerRadius(size / 2);
        ClipToBounds = true;
        VerticalAlignment = VerticalAlignment.Center;

        if (pictureFile is not null && File.Exists(pictureFile) && Images.Load(pictureFile, (int)(size * 2)) is { } bitmap)
        {
            Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
            return;
        }

        string initial = string.IsNullOrWhiteSpace(label) ? "?" : label.Trim()[..1].ToUpperInvariant();
        string colour = Colors[Math.Abs(StableHash(label)) % Colors.Length];
        Background = Palette.Hex(colour);
        Child = new TextBlock
        {
            Text = initial, FontSize = size * 0.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private static int StableHash(string s) { int h = 17; foreach (char c in s) h = h * 31 + c; return h; }
}
