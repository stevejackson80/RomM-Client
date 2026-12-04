using RommFrontend.Core.Api;

namespace RommFrontend.Core.Library;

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

    /// <summary>True when every file the server lists is extra content (dlc or update), so it reports no game file (the game is among the "content").</summary>
    public static bool HoldsOnlyDlc(RommRom rom) => rom.Files.Count > 0 && rom.Files.All(f => IsDlc(f) || IsUpdate(f));

    public static IReadOnlyList<RommRomFile> DlcFiles(RommRom rom) => rom.Files.Where(IsDlc).ToList();

    /// <summary>The extra content files to fetch for an emulator: the downloadable content, and the game updates too for one that takes them with it.</summary>
    public static IReadOnlyList<RommRomFile> ExtraFiles(RommRom rom, bool includeUpdates) =>
        rom.Files.Where(f => IsDlc(f) || (includeUpdates && IsUpdate(f))).ToList();

    /// <summary>Where an extra content file is kept in the game's extra content folder: an update goes in "update", away from the content of the same name.</summary>
    public static string ExtraRelativePath(RommRomFile f) => IsUpdate(f) ? "update/" + DlcRelativePath(f) : DlcRelativePath(f);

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
