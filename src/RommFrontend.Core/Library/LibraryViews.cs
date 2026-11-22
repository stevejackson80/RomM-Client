using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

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
