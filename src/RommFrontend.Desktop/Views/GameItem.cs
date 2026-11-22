using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>One row in the games list. The cover thumbnail, downloaded state and selection update the row live.</summary>
public sealed class GameItem : INotifyPropertyChanged
{
    private bool _cached;
    private bool _selected;
    private Bitmap? _thumb;
    private string _played = "";

    public GameItem(RommRom rom, bool cached, IBrush accent, string? platformName = null)
    {
        Rom = rom;
        _cached = cached;
        AccentBrush = accent;
        PlatformName = platformName;
    }

    public RommRom Rom { get; }
    public IBrush AccentBrush { get; }

    /// <summary>Shown in the row when the list mixes platforms (collections, search).</summary>
    public string? PlatformName { get; }

    public string Title => Rom.Title;
    public string Initial => Title.Length > 0 ? Title[..1].ToUpperInvariant() : "?";
    public bool HasSoundtrack => Rom.HasSoundtrack || RomFiles.Soundtrack(Rom).Count > 0;

    /// <summary>Second line of the row: platform, regions, size and your progress.</summary>
    public string Meta => string.Join("  ·  ", new[]
    {
        PlatformName,
        Rom.Regions.Count > 0 ? string.Join(", ", Rom.Regions) : null,
        Format.Bytes(RomFiles.GameSizeBytes(Rom)),
        Rom.AlternateVersions.Count > 0 ? $"{Rom.AlternateVersions.Count + 1} versions" : null,
        Played,
    }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>Playtime and status for the row ("2h 05m · Finished"); empty for a game you haven't touched.</summary>
    public string Played
    {
        get => _played;
        set { if (_played == value) return; _played = value; Raise(nameof(Played)); Raise(nameof(Meta)); }
    }

    public bool Cached
    {
        get => _cached;
        set { if (_cached == value) return; _cached = value; Raise(nameof(Cached)); }
    }

    public bool Selected
    {
        get => _selected;
        set { if (_selected == value) return; _selected = value; Raise(nameof(Selected)); }
    }

    public Bitmap? Thumb
    {
        get => _thumb;
        set { _thumb = value; Raise(nameof(Thumb)); }
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}
