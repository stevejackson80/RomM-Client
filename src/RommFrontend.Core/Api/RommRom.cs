using System.Text.Json.Serialization;

namespace RommFrontend.Core.Api;

/// <summary>A game on the RomM server, as the server describes it.</summary>
public sealed class RommRom
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("platform_id")] public int PlatformId { get; set; }
    [JsonPropertyName("platform_slug")] public string? PlatformSlug { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("fs_name")] public string FsName { get; set; } = "";
    [JsonPropertyName("fs_name_no_ext")] public string? FsNameNoExt { get; set; }
    [JsonPropertyName("fs_size_bytes")] public long FsSizeBytes { get; set; }
    [JsonPropertyName("summary")] public string? Summary { get; set; }
    [JsonPropertyName("path_cover_small")] public string? PathCoverSmall { get; set; }
    [JsonPropertyName("path_cover_large")] public string? PathCoverLarge { get; set; }
    [JsonPropertyName("url_cover")] public string? UrlCover { get; set; }
    [JsonPropertyName("has_multiple_files")] public bool HasMultipleFiles { get; set; }
    /// <summary>The game sits in its own folder (often alongside extras such as a soundtrack or manual).</summary>
    [JsonPropertyName("has_nested_single_file")] public bool HasNestedSingleFile { get; set; }
    [JsonPropertyName("has_simple_single_file")] public bool HasSimpleSingleFile { get; set; }
    [JsonPropertyName("has_soundtrack")] public bool HasSoundtrack { get; set; }
    [JsonPropertyName("fs_extension")] public string? FsExtension { get; set; }

    // Metadata ids: RomM treats entries that share one as the same game (a ROM plus its saves, alternate versions).
    [JsonPropertyName("igdb_id")] public int? IgdbId { get; set; }
    [JsonPropertyName("moby_id")] public int? MobyId { get; set; }
    [JsonPropertyName("ss_id")] public int? SsId { get; set; }
    [JsonPropertyName("launchbox_id")] public int? LaunchboxId { get; set; }
    [JsonPropertyName("ra_id")] public int? RaId { get; set; }
    [JsonPropertyName("tgdb_id")] public int? TgdbId { get; set; }
    [JsonPropertyName("hasheous_id")] public int? HasheousId { get; set; }

    /// <summary>Other ROMs of the same game (e.g. a hack or another region), folded under this entry by the client.</summary>
    [JsonPropertyName("alternate_versions")] public List<RommRom> AlternateVersions { get; set; } = new();

    /// <summary>Your own record for this game on the server: status, completion, rating, last played...</summary>
    [JsonPropertyName("rom_user")] public RommRomUser? RomUser { get; set; }

    /// <summary>When the game was added to the server (for "Recently added").</summary>
    [JsonPropertyName("created_at")] public DateTimeOffset? CreatedAt { get; set; }
    [JsonPropertyName("files")] public List<RommRomFile> Files { get; set; } = new();
    [JsonPropertyName("regions")] public List<string> Regions { get; set; } = new();

    [JsonIgnore] public string Title => !string.IsNullOrWhiteSpace(Name) ? Name! : (FsNameNoExt ?? FsName);
}
