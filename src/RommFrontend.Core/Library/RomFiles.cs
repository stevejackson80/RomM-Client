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

    /// <summary>Downloadable content the server holds with the game (RomM's "dlc" category: files in the game folder's dlc subfolder).</summary>
    public static bool IsDlc(RommRomFile f) =>
        f.Category != null && f.Category.Equals("dlc", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<RommRomFile> DlcFiles(RommRom rom) => rom.Files.Where(IsDlc).ToList();

    /// <summary>
    /// Where a downloadable-content file sits inside the game's dlc folder, so a pack's folders can be put back together:
    /// "Pack 1/PARAM.SFO" for a file in dlc/Pack 1. A file the server doesn't describe the folder of is just its name.
    /// </summary>
    public static string DlcRelativePath(RommRomFile f)
    {
        string[] parts = (f.FilePath ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        int at = Array.FindLastIndex(parts, p => p.Equals("dlc", StringComparison.OrdinalIgnoreCase));
        string[] below = at < 0 ? [] : parts[(at + 1)..];
        return string.Join('/', below.Append(f.FileName));
    }

    /// <summary>A game update kept with the game on the server (RomM's "update" category: files in the game folder's update subfolder).</summary>
    public static bool IsUpdate(RommRomFile f) =>
        f.Category != null && f.Category.Equals("update", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<RommRomFile> UpdateFiles(RommRom rom) => rom.Files.Where(IsUpdate).ToList();

    public static bool IsAudio(string fileName) =>
        AudioExtensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<RommRomFile> GameFiles(RommRom rom) => rom.Files.Where(IsGame).ToList();

    /// <summary>
    /// Size of what a download actually fetches: just the game files when the folder also holds extras (a soundtrack
    /// can dwarf a cartridge). Falls back to the folder size when file details are unknown.
    /// </summary>
    public static long GameSizeBytes(RommRom rom)
    {
        IReadOnlyList<RommRomFile> game = GameFiles(rom);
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
        IReadOnlyList<RommRomFile> game = GameFiles(rom);
        bool hasExtras = game.Count != rom.Files.Count;

        if (rom.Files.Count == 0 || game.Count == 0 || !hasExtras)
        {
            // A folder game whose file list we couldn't read is sent by the server as a zip of the whole folder.
            bool archive = rom.HasMultipleFiles || rom.Files.Count > 1 || (rom.Files.Count == 0 && rom.HasNestedSingleFile);
            return new DownloadPlan(rom.FsName, null, archive, archive ? "_download.zip" : rom.FsName);
        }

        List<int> ids = game.Select(f => f.Id).ToList();
        return game.Count == 1
            ? new DownloadPlan(game[0].FileName, ids, false, game[0].FileName) // the file itself, not a zip
            : new DownloadPlan(rom.FsName, ids, true, "_download.zip");
    }
}
