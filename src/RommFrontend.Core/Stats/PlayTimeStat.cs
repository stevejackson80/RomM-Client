namespace RommFrontend.Core.Stats;

/// <summary>Total time played for one game, summed from its play sessions.</summary>
public sealed class PlayTimeStat
{
    public long TotalMs { get; set; }
    public int Sessions { get; set; }
    public DateTime? LastEnd { get; set; }
}
