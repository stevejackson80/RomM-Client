using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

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
