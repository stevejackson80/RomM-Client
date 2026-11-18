using System.Text.Json.Serialization;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;

namespace RommFrontend.Core.Api;

public sealed class RommFirmware
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("md5_hash")] public string? Md5Hash { get; set; }
    [JsonPropertyName("is_verified")] public bool IsVerified { get; set; }
    [JsonPropertyName("platform_id")] public int PlatformId { get; set; }
}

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

public sealed class RommRomFile
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("category")] public string? Category { get; set; }
    [JsonPropertyName("file_path")] public string? FilePath { get; set; }
    [JsonPropertyName("is_top_level")] public bool IsTopLevel { get; set; }
}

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

/// <summary>The server's per-user record for a game (<c>rom_user</c>). Id is -1 until you have ever set anything.</summary>
public sealed class RommRomUser
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("last_played")] public DateTimeOffset? LastPlayed { get; set; }
    [JsonPropertyName("is_main_sibling")] public bool IsMainSibling { get; set; }
    [JsonPropertyName("backlogged")] public bool Backlogged { get; set; }
    [JsonPropertyName("now_playing")] public bool NowPlaying { get; set; }
    [JsonPropertyName("hidden")] public bool Hidden { get; set; }
    /// <summary>0 (unrated) to 10.</summary>
    [JsonPropertyName("rating")] public int Rating { get; set; }
    /// <summary>0 (unset) to 10.</summary>
    [JsonPropertyName("difficulty")] public int Difficulty { get; set; }
    /// <summary>0 to 100.</summary>
    [JsonPropertyName("completion")] public int Completion { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}

public sealed class RommPage<T>
{
    [JsonPropertyName("items")] public List<T> Items { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("limit")] public int Limit { get; set; }
    [JsonPropertyName("offset")] public int Offset { get; set; }
}

/// <summary>Snapshot of the synced library, persisted so the client works offline.</summary>
public sealed class LibrarySnapshot
{
    public DateTimeOffset SyncedAt { get; set; }
    public string ServerUrl { get; set; } = "";
    public List<RommPlatform> Platforms { get; set; } = new();
    public List<RommRom> Roms { get; set; } = new();

    /// <summary>Every ROM including the alternate versions folded under other entries.</summary>
    [JsonIgnore] public IEnumerable<RommRom> AllRoms => Roms.SelectMany(r => r.AlternateVersions.Prepend(r));

    /// <summary>Total time played per game (from the server's play sessions), by ROM id.</summary>
    public Dictionary<int, PlayTimeStat> Playtime { get; set; } = new();

    /// <summary>Collections from the server: the player's own, smart ones, and the automatic genre / franchise / company ones.</summary>
    public List<RommCollection> Collections { get; set; } = new();

    /// <summary>
    /// Why the last sync could not read some or all of the collections (null when it read them all): shown instead of a bare "no collections",
    /// so a refusal by the server (such as a missing permission) is not mistaken for there being none.
    /// </summary>
    public string? CollectionsProblem { get; set; }

    /// <summary>The server's library totals (games, saves, states, size), when it could be asked.</summary>
    public RommStats? Stats { get; set; }

    /// <summary>Games the server suggests.</summary>
    public List<RommRecommendation> Recommendations { get; set; } = new();
}
