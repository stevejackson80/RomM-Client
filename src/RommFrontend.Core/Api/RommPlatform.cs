using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>A platform on the RomM server, as the server describes it.</summary>
public sealed class RommPlatform
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("slug")] public string Slug { get; set; } = "";
    [JsonPropertyName("fs_slug")] public string? FsSlug { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    [JsonPropertyName("custom_name")] public string? CustomName { get; set; }
    [JsonPropertyName("rom_count")] public int RomCount { get; set; }
    [JsonPropertyName("family_name")] public string? FamilyName { get; set; }
    [JsonPropertyName("generation")] public int? Generation { get; set; }
    [JsonPropertyName("firmware")] public List<RommFirmware> Firmware { get; set; } = new();

    [JsonIgnore] public string Title => new[] { CustomName, DisplayName, Name }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? Slug;
}
