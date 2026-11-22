using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

/// <summary>A play session to send to the server.</summary>
public sealed class PlaySessionEntry
{
    [JsonPropertyName("rom_id")] public int? RomId { get; set; }
    [JsonPropertyName("start_time")] public DateTime StartTime { get; set; }
    [JsonPropertyName("end_time")] public DateTime EndTime { get; set; }
    [JsonPropertyName("duration_ms")] public long DurationMs { get; set; }
}
