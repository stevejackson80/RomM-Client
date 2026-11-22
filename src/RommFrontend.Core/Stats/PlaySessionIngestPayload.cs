using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

/// <summary>The play sessions sent to the RomM server in one request.</summary>
public sealed class PlaySessionIngestPayload
{
    [JsonPropertyName("device_id")] public string? DeviceId { get; set; }
    [JsonPropertyName("sessions")] public List<PlaySessionEntry> Sessions { get; set; } = new();
}
