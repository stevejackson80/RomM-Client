using System.Text.Json.Serialization;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;

namespace RommFrontend.Core.Api;

/// <summary>Snapshot of the synced library, persisted so the client works offline.</summary>
public sealed class LibrarySnapshot
{
    public DateTimeOffset SyncedAt { get; set; }
    public string ServerUrl { get; set; } = "";
    public List<RommPlatform> Platforms { get; set; } = new();
    public List<RommRom> Roms { get; set; } = new();

    /// <summary>Every ROM including the alternate versions folded under other entries.</summary>
    [JsonIgnore] public IEnumerable<RommRom> AllRoms => Roms.SelectMany(r => r.AlternateVersions.Prepend(r));

    /// <summary>Total time played per game (from the server's play sessions), by ROM id.</summary>
    public Dictionary<int, PlayTimeStat> Playtime { get; set; } = new();

    /// <summary>Collections from the server: the player's own, smart ones, and the automatic genre / franchise / company ones.</summary>
    public List<RommCollection> Collections { get; set; } = new();

    /// <summary>
    /// Why the last sync could not read some or all of the collections (null when it read them all): shown instead of a bare "no collections",
    /// so a refusal by the server (such as a missing permission) is not mistaken for there being none.
    /// </summary>
    public string? CollectionsProblem { get; set; }

    /// <summary>The server's library totals (games, saves, states, size), when it could be asked.</summary>
    public RommStats? Stats { get; set; }

    /// <summary>Games the server suggests.</summary>
    public List<RommRecommendation> Recommendations { get; set; } = new();
}
