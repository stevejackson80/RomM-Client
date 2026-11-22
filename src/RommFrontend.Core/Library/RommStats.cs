using System.Text.Json.Serialization;

namespace RommFrontend.Core.Library;

/// <summary>Library totals as RomM counts them.</summary>
public sealed class RommStats
{
    [JsonPropertyName("PLATFORMS")] public int Platforms { get; set; }
    [JsonPropertyName("ROMS")] public int Roms { get; set; }
    [JsonPropertyName("SAVES")] public int Saves { get; set; }
    [JsonPropertyName("STATES")] public int States { get; set; }
    [JsonPropertyName("SCREENSHOTS")] public int Screenshots { get; set; }
    [JsonPropertyName("TOTAL_FILESIZE_BYTES")] public long TotalFilesizeBytes { get; set; }
}
