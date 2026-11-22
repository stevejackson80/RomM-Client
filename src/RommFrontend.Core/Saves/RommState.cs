using System.Text.Json.Serialization;

namespace RommFrontend.Core.Saves;

/// <summary>A save state as the server describes it.</summary>
public sealed class RommState
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("rom_id")] public int RomId { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("emulator")] public string? Emulator { get; set; }
    [JsonPropertyName("core")] public string? Core { get; set; }
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }

    public string Stamp => SyncStamp.FromTime(UpdatedAt, FileSizeBytes);
}
