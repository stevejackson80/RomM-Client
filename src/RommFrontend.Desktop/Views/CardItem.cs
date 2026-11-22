using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>A game shown as a cover card on the Home page.</summary>
public sealed class CardItem : INotifyPropertyChanged
{
    private Bitmap? _cover;
    private bool _selected;

    public CardItem(RommRom rom, RommPlatform? platform, string? caption = null)
    {
        Rom = rom;
        Caption = caption ?? platform?.Title ?? "";
        AccentBrush = Palette.Brush(Palette.ParseAccent(PlatformStyle.AccentHex(platform?.Slug ?? "", platform?.FamilyName)));
    }

    public RommRom Rom { get; }
    public IBrush AccentBrush { get; }
    public string Title => Rom.Title;
    public string Caption { get; }
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";

    public Bitmap? Cover
    {
        get => _cover;
        set { _cover = value; Raise(nameof(Cover)); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}
