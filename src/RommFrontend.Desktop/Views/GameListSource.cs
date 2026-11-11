using System.ComponentModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// What a game list shows: one platform's games, one collection's games, or every game (the Search page). The list itself,
/// with its cover, detail panel and search box, is the same screen in all three cases.
/// </summary>
public sealed class GameListSource
{
    public required string Title { get; init; }
    public required IReadOnlyList<RommRom> Roms { get; init; }
    public required string AccentHex { get; init; }

    /// <summary>Set for a single platform (its logo is shown); null for collections and search.</summary>
    public RommPlatform? Platform { get; init; }

    /// <summary>The games come from several platforms, so each row names its platform.</summary>
    public bool MixedPlatforms { get; init; }

    /// <summary>The Search page: a main page of its own, not something opened from another page.</summary>
    public bool IsSearchPage { get; init; }

    /// <summary>Name of an icon (see <see cref="Icons"/>) shown in place of the platform logo.</summary>
    public string? Icon { get; init; }

    /// <summary>Highlight this game when the list opens.</summary>
    public int? SelectRomId { get; init; }

    public static GameListSource ForPlatform(LibrarySnapshot? snap, RommPlatform platform, int? selectRomId = null) => new()
    {
        Title = platform.Title,
        Platform = platform,
        AccentHex = PlatformStyle.AccentHex(platform.Slug, platform.FamilyName),
        Roms = (snap?.Roms ?? new()).Where(r => r.PlatformId == platform.Id).ToList(),
        SelectRomId = selectRomId,
    };

    public static GameListSource ForCollection(LibrarySnapshot snap, RommCollection collection) => new()
    {
        Title = collection.Name,
        AccentHex = "#58A6FF",
        Roms = LibraryViews.Roms(snap, collection),
        MixedPlatforms = true,
        Icon = "collections",
    };

    public static GameListSource ForSearch(LibrarySnapshot? snap) => new()
    {
        Title = "Search",
        AccentHex = "#58A6FF",
        Roms = snap?.Roms ?? new(),
        MixedPlatforms = true,
        IsSearchPage = true,
        Icon = "search",
    };
}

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
