using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

/// <summary>How to fetch a ROM from the server: which files, and whether the result is an archive.</summary>
/// <param name="ContentName">File-name segment of the content URL.</param>
/// <param name="FileIds">Restrict the download to these file ids (null = whatever the server packages by default).</param>
/// <param name="IsArchive">The server will send a zip that must be extracted.</param>
/// <param name="LocalName">File name to save a non-archive download as.</param>
public sealed record DownloadPlan(string ContentName, IReadOnlyList<int>? FileIds, bool IsArchive, string LocalName);

/// <summary>Decides which of a ROM's files are the game, which are extras (soundtrack, manuals...), and how to download.</summary>
public static class RomFiles
{
    private static readonly string[] AudioExtensions = [".mp3", ".flac", ".ogg", ".opus", ".wav", ".m4a", ".aac", ".wma"];

    /// <summary>Files with no category are treated as game files (older servers don't categorise).</summary>
    public static bool IsGame(RommRomFile f) =>
        string.IsNullOrWhiteSpace(f.Category) || f.Category.Equals("game", StringComparison.OrdinalIgnoreCase);

    public static bool IsSoundtrack(RommRomFile f) =>
        f.Category != null && f.Category.Equals("soundtrack", StringComparison.OrdinalIgnoreCase);

    public static bool IsAudio(string fileName) =>
        AudioExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<RommRomFile> GameFiles(RommRom rom) => rom.Files.Where(IsGame).ToList();

    /// <summary>
    /// Size of what a download actually fetches: just the game files when the folder also holds extras (a soundtrack
    /// can dwarf a cartridge). Falls back to the folder size when file details are unknown.
    /// </summary>
    public static long GameSizeBytes(RommRom rom)
    {
        var game = GameFiles(rom);
        return game.Count > 0 && game.Count != rom.Files.Count ? game.Sum(f => f.FileSizeBytes) : rom.FsSizeBytes;
    }

    /// <summary>Soundtrack tracks in play order (by name, so "01 ..." precedes "02 ...").</summary>
    public static IReadOnlyList<RommRomFile> Soundtrack(RommRom rom) =>
        rom.Files.Where(IsSoundtrack).OrderBy(f => f.FileName, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>
    /// True when the list data says the file list is worth fetching (extras may exist) but we don't have it yet.
    /// The server's list endpoint omits per-file details.
    /// </summary>
    public static bool NeedsFileDetails(RommRom rom) =>
        rom.Files.Count == 0 && (rom.HasNestedSingleFile || rom.HasMultipleFiles || rom.HasSoundtrack);

    /// <summary>
    /// Without file details (or when the game is the only thing in the folder) the server's default package is used.
    /// When extras exist, only the game files are requested so soundtracks and manuals never ride along.
    /// </summary>
    public static DownloadPlan PlanDownload(RommRom rom)
    {
        var game = GameFiles(rom);
        var hasExtras = game.Count != rom.Files.Count;

        if (rom.Files.Count == 0 || game.Count == 0 || !hasExtras)
        {
            // A folder game whose file list we couldn't read is sent by the server as a zip of the whole folder.
            var archive = rom.HasMultipleFiles || rom.Files.Count > 1 || (rom.Files.Count == 0 && rom.HasNestedSingleFile);
            return new DownloadPlan(rom.FsName, null, archive, archive ? "_download.zip" : rom.FsName);
        }

        var ids = game.Select(f => f.Id).ToList();
        return game.Count == 1
            ? new DownloadPlan(game[0].FileName, ids, false, game[0].FileName) // the file itself, not a zip
            : new DownloadPlan(rom.FsName, ids, true, "_download.zip");
    }
}
