using System.Text.RegularExpressions;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

/// <summary>
/// Cleans up the server's raw ROM list the way RomM's own web page does. Emulator save files that were dropped into
/// the ROM folders (.srm, .sav, save states) are not games and are hidden. ROMs that share a metadata id are the same
/// game, so they appear once, with the other ROMs kept as <see cref="RommRom.AlternateVersions"/>.
/// </summary>
public static partial class LibraryGrouping
{
    private static readonly HashSet<string> SaveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "sav", "srm", "dsv", "eep", "fla", "mcr", "mc", "state", "sta", "oops", "rtc", "nv",
    };

    // gs0-gs9 (Genesis Plus GX), st0-st9 / ss0-ss9 (various), state1, state23 ... (RetroArch, Snes9x)
    [GeneratedRegex(@"^(gs|st|ss)\d$|^state\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberedState();

    public static bool IsSaveOrState(RommRom rom)
    {
        string ext = (rom.FsExtension ?? Path.GetExtension(rom.FsName)).TrimStart('.');
        return ext.Length > 0 && (SaveExtensions.Contains(ext) || NumberedState().IsMatch(ext));
    }

    /// <summary>Returns the visible games in the server's original order.</summary>
    public static List<RommRom> Apply(IReadOnlyList<RommRom> roms)
    {
        Dictionary<(int Platform, string Key), List<RommRom>> groups = new();
        Dictionary<RommRom, int> firstSeen = new(ReferenceEqualityComparer.Instance);
        List<RommRom> result = new();

        for (int i = 0; i < roms.Count; i++)
        {
            RommRom rom = roms[i];
            if (IsSaveOrState(rom)) continue;
            rom.AlternateVersions = new(); // recomputed from scratch on every sync

            if (MetadataKey(rom) is not { } key) { firstSeen[rom] = i; result.Add(rom); continue; }
            if (!groups.TryGetValue((rom.PlatformId, key), out List<RommRom>? members))
                groups[(rom.PlatformId, key)] = members = new();
            members.Add(rom);
            firstSeen[rom] = i;
        }

        foreach (List<RommRom> members in groups.Values)
        {
            // The base game is the one with the plainest name ("Sonic the Hedgehog" before "Sonic the Hedgehog FM").
            List<RommRom> ordered = members.OrderBy(r => Path.GetFileNameWithoutExtension(r.FsName).Length).ThenBy(r => r.Id).ToList();
            RommRom primary = ordered[0];
            primary.AlternateVersions = ordered.Skip(1).OrderBy(r => r.Id).ToList();
            result.Add(primary);
        }

        return result.OrderBy(r => firstSeen[r]).ToList();
    }

    /// <summary>The first metadata id the entry has, tagged with its provider so ids from different providers never collide.</summary>
    private static string? MetadataKey(RommRom r) =>
        r.IgdbId is { } igdb ? $"igdb:{igdb}"
        : r.MobyId is { } moby ? $"moby:{moby}"
        : r.SsId is { } ss ? $"ss:{ss}"
        : r.LaunchboxId is { } lb ? $"lb:{lb}"
        : r.RaId is { } ra ? $"ra:{ra}"
        : r.TgdbId is { } tgdb ? $"tgdb:{tgdb}"
        : r.HasheousId is { } h ? $"hasheous:{h}"
        : null;
}
