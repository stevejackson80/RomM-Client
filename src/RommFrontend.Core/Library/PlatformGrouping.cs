using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Library;

/// <summary>The platforms on one manufacturer's heading (Nintendo, Sega, Sony...) in the order they are shown.</summary>
public sealed record PlatformGroup(string Manufacturer, IReadOnlyList<RommPlatform> Platforms);

/// <summary>Sorts the Platforms page by who made the console.</summary>
public static class PlatformGrouping
{
    /// <summary>The heading for platforms whose maker is not known.</summary>
    public const string Other = "Other";

    // Used only when the server gives no family for a platform (canonical slugs from PlatformCatalog).
    private static readonly Dictionary<string, string> BySlug = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nes"] = "Nintendo", ["snes"] = "Nintendo", ["n64"] = "Nintendo", ["ngc"] = "Nintendo", ["wii"] = "Nintendo", ["wiiu"] = "Nintendo",
        ["switch"] = "Nintendo", ["gb"] = "Nintendo", ["gbc"] = "Nintendo", ["gba"] = "Nintendo", ["nds"] = "Nintendo", ["3ds"] = "Nintendo",
        ["genesis"] = "Sega", ["sms"] = "Sega", ["segacd"] = "Sega", ["sega32"] = "Sega", ["saturn"] = "Sega", ["dc"] = "Sega", ["gamegear"] = "Sega",
        ["psx"] = "Sony", ["ps2"] = "Sony", ["ps3"] = "Sony", ["psp"] = "Sony", ["psvita"] = "Sony",
        ["xbox"] = "Microsoft", ["xbox360"] = "Microsoft",
        ["atari2600"] = "Atari", ["atari7800"] = "Atari", ["lynx"] = "Atari", ["jaguar"] = "Atari",
        ["tg16"] = "NEC", ["neogeo"] = "SNK",
    };

    // The order within a maker for platforms the server gives no generation (it sends -1 for computers), so each sits with the consoles
    // of its time: the Amiga (1985) before the Amiga CD32 (generation 5), the Commodore machines in the order they came out.
    private static readonly Dictionary<string, int> FallbackGeneration = new(StringComparer.OrdinalIgnoreCase)
    {
        ["amiga"] = 4, ["cpet"] = 1, ["vic-20"] = 2, ["c64"] = 3, ["c-plus-4"] = 3, ["c128"] = 3,
    };

    /// <summary>The generation the platforms are put in order by: the server's, else the fallback, else last.</summary>
    private static int GenerationOf(RommPlatform p) =>
        p.Generation is > 0 ? p.Generation.Value
        : FallbackGeneration.TryGetValue(PlatformCatalog.Canonical(p.Slug), out int g) ? g : int.MaxValue;

    /// <summary>The manufacturer's name: the server's family for the platform, else what the platform is known to be, else <see cref="Other"/>.</summary>
    public static string Manufacturer(RommPlatform p)
    {
        if (!string.IsNullOrWhiteSpace(p.FamilyName)) return p.FamilyName.Trim();
        return BySlug.TryGetValue(PlatformCatalog.Canonical(p.Slug), out string? maker) ? maker : Other;
    }

    /// <summary>
    /// Manufacturers in alphabetical order (<see cref="Other"/> last); within one, oldest generation first, then by name.
    /// Names that differ only in capitals are one manufacturer.
    /// </summary>
    public static List<PlatformGroup> Group(IEnumerable<RommPlatform> platforms) =>
        platforms
            .GroupBy(Manufacturer, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => string.Equals(g.Key, Other, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PlatformGroup(g.Key, g
                .OrderBy(GenerationOf)
                .ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
                .ToList()))
            .ToList();
}
