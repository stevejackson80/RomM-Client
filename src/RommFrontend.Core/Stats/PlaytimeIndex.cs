namespace RommFrontend.Core.Stats;

/// <summary>Builds the per-game playtime index from the server's play sessions.</summary>
public static class PlaytimeIndex
{
    public static Dictionary<int, PlayTimeStat> Build(IEnumerable<PlaySessionRecord> sessions)
    {
        Dictionary<int, PlayTimeStat> index = new();
        foreach (PlaySessionRecord s in sessions)
        {
            if (s.RomId is not { } id || s.DurationMs <= 0) continue; // sessions not tied to a game can't be attributed
            if (!index.TryGetValue(id, out PlayTimeStat? stat)) index[id] = stat = new PlayTimeStat();
            stat.TotalMs += s.DurationMs;
            stat.Sessions++;
            if (stat.LastEnd is null || s.EndTime > stat.LastEnd) stat.LastEnd = s.EndTime;
        }
        return index;
    }
}
