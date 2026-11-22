using System.Text.Json.Serialization;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

/// <summary>The kinds of collection RomM offers, in the order the Collections page lists them.</summary>
public static class CollectionKind
{
    public const string Mine = "mine";
    public const string Smart = "smart";
    public const string Genre = "genre";
    public const string Franchise = "franchise";
    public const string Company = "company";
    public const string Mode = "mode";
    public const string Series = "collection";

    /// <summary>The automatic collections RomM builds from game data, as the <c>type</c> it expects when asked.</summary>
    public static readonly IReadOnlyList<string> Virtual = [Genre, Franchise, Company, Mode, Series];

    public static readonly IReadOnlyList<string> All = [Mine, Smart, .. Virtual];

    public static string Heading(string kind) => kind switch
    {
        Mine => "My collections",
        Smart => "Smart collections",
        Genre => "Genres",
        Franchise => "Franchises",
        Company => "Companies",
        Mode => "Game modes",
        Series => "Series",
        _ => "Collections",
    };
}

/// <summary>A group of games: one the player made, a smart filter, or one RomM builds automatically (a genre, a franchise...).</summary>
public sealed class RommCollection
{
    /// <summary>The server's id: a number for collections the player made, a long text for automatic ones.</summary>
    [JsonPropertyName("id")] public System.Text.Json.JsonElement RawId { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("rom_ids")] public List<int> RomIds { get; set; } = new();
    [JsonPropertyName("rom_count")] public int RomCount { get; set; }
    [JsonPropertyName("path_cover_small")] public string? PathCoverSmall { get; set; }
    [JsonPropertyName("path_covers_small")] public List<string> PathCoversSmall { get; set; } = new();

    /// <summary>One of <see cref="CollectionKind"/>; set while syncing, since the server does not say which list a collection came from.</summary>
    public string Kind { get; set; } = CollectionKind.Mine;

    public int Count => RomIds.Count > 0 ? RomIds.Count : RomCount;

    /// <summary>Identifies the collection across syncs (the name and kind, since automatic ones have no stable number).</summary>
    public string Key => $"{Kind}:{Name}";
}

/// <summary>Library totals as RomM counts them.</summary>
public sealed class RommStats
{
    [JsonPropertyName("PLATFORMS")] public int Platforms { get; set; }
    [JsonPropertyName("ROMS")] public int Roms { get; set; }
    [JsonPropertyName("SAVES")] public int Saves { get; set; }
    [JsonPropertyName("STATES")] public int States { get; set; }
    [JsonPropertyName("SCREENSHOTS")] public int Screenshots { get; set; }
    [JsonPropertyName("TOTAL_FILESIZE_BYTES")] public long TotalFilesizeBytes { get; set; }
}

/// <summary>A game RomM suggests, with the reasons it gives.</summary>
public sealed class RommRecommendation
{
    public sealed class Ref { [JsonPropertyName("id")] public int Id { get; set; } }
    public sealed class Reason
    {
        [JsonPropertyName("facet")] public string Facet { get; set; } = "";
        [JsonPropertyName("value")] public string Value { get; set; } = "";
    }

    [JsonPropertyName("rom")] public Ref? Rom { get; set; }
    [JsonPropertyName("score")] public double Score { get; set; }
    [JsonPropertyName("reasons")] public List<Reason> Reasons { get; set; } = new();
    [JsonPropertyName("seed_rom_id")] public int? SeedRomId { get; set; }
    [JsonPropertyName("seed_rom_name")] public string? SeedRomName { get; set; }

    /// <summary>"Because you played Wipeout 3" style line for the card.</summary>
    public string Why =>
        !string.IsNullOrEmpty(SeedRomName) ? $"Because of {SeedRomName}"
        : Reasons.Count > 0 ? Reasons[0].Value
        : "";
}

/// <summary>A section of the Collections page.</summary>
public sealed record CollectionSection(string Kind, string Heading, IReadOnlyList<RommCollection> Collections);

/// <summary>What the Home and Collections pages show, worked out from the synced library.</summary>
public static class LibraryViews
{
    /// <summary>Every game id (including versions folded under another entry) mapped to the entry the library shows for it.</summary>
    public static Dictionary<int, RommRom> VisibleById(LibrarySnapshot snap)
    {
        Dictionary<int, RommRom> map = new();
        foreach (RommRom rom in snap.Roms)
        {
            map[rom.Id] = rom;
            foreach (RommRom alt in rom.AlternateVersions) map[alt.Id] = rom;
        }
        return map;
    }

    /// <summary>The games in a collection that this library shows, each once, in name order.</summary>
    public static IReadOnlyList<RommRom> Roms(LibrarySnapshot snap, RommCollection collection)
    {
        Dictionary<int, RommRom> visible = VisibleById(snap);
        return collection.RomIds.Select(id => visible.GetValueOrDefault(id)).Where(r => r is not null).Cast<RommRom>()
            .DistinctBy(r => r.Id).OrderBy(r => r.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Collections grouped the way the web client does, skipping empty groups and collections with nothing to show.</summary>
    public static IReadOnlyList<CollectionSection> Sections(LibrarySnapshot snap)
    {
        Dictionary<int, RommRom> visible = VisibleById(snap);
        List<CollectionSection> sections = new();
        foreach (string kind in CollectionKind.All)
        {
            List<RommCollection> items = snap.Collections
                .Where(c => c.Kind == kind && c.RomIds.Any(visible.ContainsKey))
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
            if (items.Count > 0) sections.Add(new CollectionSection(kind, CollectionKind.Heading(kind), items));
        }
        return sections;
    }

    /// <summary>The newest games, by when they were added to the server.</summary>
    public static IReadOnlyList<RommRom> RecentlyAdded(LibrarySnapshot snap, int count) =>
        snap.Roms.Where(r => r.CreatedAt is not null).OrderByDescending(r => r.CreatedAt).Take(count).ToList();

    /// <summary>RomM's suggestions that this library has, best first, each game once.</summary>
    public static IReadOnlyList<(RommRom Rom, RommRecommendation Recommendation)> Recommended(LibrarySnapshot snap, int count)
    {
        Dictionary<int, RommRom> visible = VisibleById(snap);
        return snap.Recommendations
            .Where(r => r.Rom is not null && visible.ContainsKey(r.Rom.Id))
            .OrderByDescending(r => r.Score)
            .Select(r => (Rom: visible[r.Rom!.Id], Recommendation: r))
            .DistinctBy(x => x.Rom.Id)
            .Take(count).ToList();
    }
}
