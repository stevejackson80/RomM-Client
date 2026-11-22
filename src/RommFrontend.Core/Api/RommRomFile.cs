using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>One file of a game on the RomM server, with the category RomM files it under (game, dlc, update and so on).</summary>
public sealed class RommRomFile
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("category")] public string? Category { get; set; }
    [JsonPropertyName("file_path")] public string? FilePath { get; set; }
    [JsonPropertyName("is_top_level")] public bool IsTopLevel { get; set; }
}
