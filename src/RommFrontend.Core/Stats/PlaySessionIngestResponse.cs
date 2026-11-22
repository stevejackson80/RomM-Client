using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

/// <summary>The server's answer to a batch of play sessions: how many were kept and what happened to each.</summary>
public sealed class PlaySessionIngestResponse
{
    [JsonPropertyName("results")] public List<PlaySessionIngestResult> Results { get; set; } = new();
    [JsonPropertyName("created_count")] public int CreatedCount { get; set; }
    [JsonPropertyName("skipped_count")] public int SkippedCount { get; set; }
}
