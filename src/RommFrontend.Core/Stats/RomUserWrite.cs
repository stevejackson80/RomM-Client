using System.Text.Json.Serialization;

namespace RommFrontend.Core.Stats;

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
