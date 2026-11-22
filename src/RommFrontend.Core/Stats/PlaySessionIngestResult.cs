using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

/// <summary>What the server did with one play session of a batch.</summary>
public sealed class PlaySessionIngestResult
{
    [JsonPropertyName("index")] public int Index { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}
