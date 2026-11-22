using System.Text.Json.Serialization;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Stats;

/// <summary>The game states RomM tracks (the server stores these exact strings).</summary>
public static class RomStatus
{
    public const string Incomplete = "incomplete";
    public const string Finished = "finished";
    public const string Completed100 = "completed_100";
    public const string Retired = "retired";
    public const string NeverPlaying = "never_playing";

    public static readonly IReadOnlyList<string> All = [Incomplete, Finished, Completed100, Retired, NeverPlaying];

    public static string Display(string? status) => status switch
    {
        Incomplete => "Incomplete",
        Finished => "Finished",
        Completed100 => "Completed 100%",
        Retired => "Retired",
        NeverPlaying => "Never playing",
        _ => "Not set",
    };
}

/// <summary>One play session as the server stores it (timestamps are UTC).</summary>
public sealed class PlaySessionRecord
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("device_id")] public string? DeviceId { get; set; }
    [JsonPropertyName("rom_id")] public int? RomId { get; set; }
    [JsonPropertyName("start_time")] public DateTime StartTime { get; set; }
    [JsonPropertyName("end_time")] public DateTime EndTime { get; set; }
    [JsonPropertyName("duration_ms")] public long DurationMs { get; set; }
}

/// <summary>A play session to send to the server.</summary>
public sealed class PlaySessionEntry
{
    [JsonPropertyName("rom_id")] public int? RomId { get; set; }
    [JsonPropertyName("start_time")] public DateTime StartTime { get; set; }
    [JsonPropertyName("end_time")] public DateTime EndTime { get; set; }
    [JsonPropertyName("duration_ms")] public long DurationMs { get; set; }
}

public sealed class PlaySessionIngestPayload
{
    [JsonPropertyName("device_id")] public string? DeviceId { get; set; }
    [JsonPropertyName("sessions")] public List<PlaySessionEntry> Sessions { get; set; } = new();
}

public sealed class PlaySessionIngestResult
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}

public sealed class PlaySessionIngestResponse
{
    [JsonPropertyName("results")] public List<PlaySessionIngestResult> Results { get; set; } = new();
    [JsonPropertyName("created_count")] public int CreatedCount { get; set; }
    [JsonPropertyName("skipped_count")] public int SkippedCount { get; set; }
}

/// <summary>The editable fields of a game's user record, sent whole so no server interprets "missing" as "reset".</summary>
public sealed class RomUserWrite
{
    [JsonPropertyName("is_main_sibling")] public bool IsMainSibling { get; set; }
    [JsonPropertyName("backlogged")] public bool Backlogged { get; set; }
    [JsonPropertyName("now_playing")] public bool NowPlaying { get; set; }
    [JsonPropertyName("hidden")] public bool Hidden { get; set; }
    [JsonPropertyName("rating")] public int Rating { get; set; }
    [JsonPropertyName("difficulty")] public int Difficulty { get; set; }
    [JsonPropertyName("completion")] public int Completion { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}

/// <summary>How this computer introduces itself to the server's device list.</summary>
public sealed class DeviceRegistration
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "Windows";
    [JsonPropertyName("client")] public string Client { get; set; } = "RomM Frontend";
    [JsonPropertyName("client_version")] public string? ClientVersion { get; set; }
    [JsonPropertyName("hostname")] public string? Hostname { get; set; }
    /// <summary>If this computer is already registered, reuse that entry rather than adding a duplicate.</summary>
    [JsonPropertyName("allow_existing")] public bool AllowExisting { get; set; } = true;

    public static DeviceRegistration ForThisComputer(string? version) => new()
    {
        Name = Environment.MachineName,
        Hostname = Environment.MachineName,
        ClientVersion = version,
    };
}

/// <summary>Total time played for one game, summed from its play sessions.</summary>
public sealed class PlayTimeStat
{
    public long TotalMs { get; set; }
    public int Sessions { get; set; }
    public DateTime? LastEnd { get; set; }
}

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
