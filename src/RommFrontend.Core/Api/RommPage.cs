using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>One page of a list from the RomM server, with the totals needed to ask for the next one.</summary>
public sealed class RommPage<T>
{
    [JsonPropertyName("items")] public List<T> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("limit")] public int Limit { get; set; }
    [JsonPropertyName("offset")] public int Offset { get; set; }
}
