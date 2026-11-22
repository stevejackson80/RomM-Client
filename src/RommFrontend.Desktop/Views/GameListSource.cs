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
