using System.Text.Json.Serialization;

namespace RommFrontend.Core.Library;

/// <summary>A game RomM suggests, with the reasons it gives.</summary>
public sealed class RommRecommendation
{
    /// <summary>A reference to a game by its id.</summary>
    public sealed class Ref { [JsonPropertyName("id")] public int Id { get; set; } }
    /// <summary>One thing about a game (such as a genre) that made RomM suggest it.</summary>
    public sealed class Reason
    {
        [JsonPropertyName("facet")] public string Facet { get; set; } = "";
        [JsonPropertyName("value")] public string Value { get; set; } = "";
    }

    [JsonPropertyName("rom")] public Ref? Rom { get; set; }
    [JsonPropertyName("score")] public double Score { get; set; }
    [JsonPropertyName("reasons")] public List<Reason> Reasons { get; set; } = new();
    [JsonPropertyName("seed_rom_id")] public int? SeedRomId { get; set; }
    [JsonPropertyName("seed_rom_name")] public string? SeedRomName { get; set; }

    /// <summary>"Because you played Wipeout 3" style line for the card.</summary>
    public string Why =>
        !string.IsNullOrEmpty(SeedRomName) ? $"Because of {SeedRomName}"
        : Reasons.Count > 0 ? Reasons[0].Value
        : "";
}
