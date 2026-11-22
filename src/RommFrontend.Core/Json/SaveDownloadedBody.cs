using System.Text.Json.Serialization;

namespace RommFrontend.Core.Json;

/// <summary>Body of the "this device now has that save" call (a named type, since source generation can't do anonymous ones).</summary>
internal sealed class SaveDownloadedBody
{
    [JsonPropertyName("device_id")] public string DeviceId { get; set; } = "";
    [JsonPropertyName("content_hash")] public string? ContentHash { get; set; }
}
