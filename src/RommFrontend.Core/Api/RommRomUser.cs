using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>The server's per-user record for a game (<c>rom_user</c>). Id is -1 until you have ever set anything.</summary>
public sealed class RommRomUser
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("last_played")] public DateTimeOffset? LastPlayed { get; set; }
    [JsonPropertyName("is_main_sibling")] public bool IsMainSibling { get; set; }
    [JsonPropertyName("backlogged")] public bool Backlogged { get; set; }
    [JsonPropertyName("now_playing")] public bool NowPlaying { get; set; }
    [JsonPropertyName("hidden")] public bool Hidden { get; set; }
    /// <summary>0 (unrated) to 10.</summary>
    [JsonPropertyName("rating")] public int Rating { get; set; }
    /// <summary>0 (unset) to 10.</summary>
    [JsonPropertyName("difficulty")] public int Difficulty { get; set; }
    /// <summary>0 to 100.</summary>
    [JsonPropertyName("completion")] public int Completion { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}
