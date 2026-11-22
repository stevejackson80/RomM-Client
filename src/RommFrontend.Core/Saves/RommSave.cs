using System.Text.Json.Serialization;

namespace RommFrontend.Core.Saves;

/// <summary>A save as the server describes it.</summary>
public sealed class RommSave
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("rom_id")] public int RomId { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("slot")] public string? Slot { get; set; }
    [JsonPropertyName("emulator")] public string? Emulator { get; set; }
    [JsonPropertyName("content_hash")] public string? ContentHash { get; set; }
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
    [JsonPropertyName("origin_device_id")] public string? OriginDeviceId { get; set; }

    /// <summary>Changes whenever the server's copy changes (its hash when it has one, else its timestamp and size).</summary>
    public string Stamp => !string.IsNullOrEmpty(ContentHash) ? ContentHash : SyncStamp.FromTime(UpdatedAt, FileSizeBytes);
}
