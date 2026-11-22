using System.Text.Json.Serialization;

namespace RommFrontend.Core.Library;

/// <summary>A group of games: one the player made, a smart filter, or one RomM builds automatically (a genre, a franchise...).</summary>
public sealed class RommCollection
{
    /// <summary>The server's id: a number for collections the player made, a long text for automatic ones.</summary>
    [JsonPropertyName("id")] public System.Text.Json.JsonElement RawId { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("rom_ids")] public List<int> RomIds { get; set; } = new();
    [JsonPropertyName("rom_count")] public int RomCount { get; set; }
    [JsonPropertyName("path_cover_small")] public string? PathCoverSmall { get; set; }
    [JsonPropertyName("path_covers_small")] public List<string> PathCoversSmall { get; set; } = new();

    /// <summary>One of <see cref="CollectionKind"/>; set while syncing, since the server does not say which list a collection came from.</summary>
    public string Kind { get; set; } = CollectionKind.Mine;

    public int Count => RomIds.Count > 0 ? RomIds.Count : RomCount;

    /// <summary>Identifies the collection across syncs (the name and kind, since automatic ones have no stable number).</summary>
    public string Key => $"{Kind}:{Name}";
}
