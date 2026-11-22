using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>A firmware (BIOS) file kept on the RomM server for a platform.</summary>
public sealed class RommFirmware
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("md5_hash")] public string? Md5Hash { get; set; }
    [JsonPropertyName("is_verified")] public bool IsVerified { get; set; }
    [JsonPropertyName("platform_id")] public int PlatformId { get; set; }
}
