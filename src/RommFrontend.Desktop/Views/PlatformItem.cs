using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One platform tile.</summary>
public sealed class PlatformItem : INotifyPropertyChanged
{
    private Bitmap? _icon;
    private bool _selected;

    public PlatformItem(RommPlatform platform, int gameCount, int downloaded, string emulatorText)
    {
        Platform = platform;
        GameCount = gameCount;
        Downloaded = downloaded;
        EmulatorText = emulatorText;
        AccentColor = Palette.ParseAccent(PlatformStyle.AccentHex(platform.Slug, platform.FamilyName));
        AccentBrush = Palette.Brush(AccentColor);
    }

    public RommPlatform Platform { get; }
    public int GameCount { get; }
    public int Downloaded { get; }
    public string EmulatorText { get; }
    public Color AccentColor { get; }
    public IBrush AccentBrush { get; }

    public string Title => Platform.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public string CountText => GameCount == 1 ? "1 game" : $"{GameCount} games";

    public string Subtitle => string.Join("  ·  ", new[]
    {
        Platform.FamilyName,
        Platform.Generation is > 0 ? $"Generation {Platform.Generation}" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public Bitmap? Icon
    {
        get => _icon;
        set { _icon = value; Raise(nameof(Icon)); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}
