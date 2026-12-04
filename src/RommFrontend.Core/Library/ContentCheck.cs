using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Library;

/// <summary>
/// The rules for telling what is new or different on the server for a game that was downloaded earlier. Extra files (downloadable
/// content, updates) are compared with what is in the game's extra content folder; the game's own files are compared with a note
/// written when the game was downloaded, since they are unpacked or renamed and can't be compared on disk.
/// </summary>
public static class ContentCheck
{
    /// <summary>The note of a game's own files: one "name|size" line each, the files as the server listed them.</summary>
    public static string GameNote(RommRom rom) =>
        string.Join('\n', RomFiles.GameFiles(rom).Select(f => $"{f.FileName}|{f.FileSizeBytes}").Order(StringComparer.Ordinal));

    /// <summary>
    /// The game files that are new or a different size from the note. Nothing when the server lists no files at all (the details are
    /// not known, which says nothing about the game).
    /// </summary>
    public static IReadOnlyList<ContentChange> GameChanges(RommRom rom, string note)
    {
        if (rom.Files.Count == 0) return [];
        Dictionary<string, long> before = new(StringComparer.Ordinal);
        foreach (string line in note.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int bar = line.LastIndexOf('|');
            if (bar > 0 && long.TryParse(line[(bar + 1)..], out long size)) before[line[..bar]] = size;
        }
        List<ContentChange> changes = new();
        foreach (RommRomFile file in RomFiles.GameFiles(rom))
        {
            if (!before.TryGetValue(file.FileName, out long was)) changes.Add(new ContentChange(file.FileName, file.FileSizeBytes, ContentGroup.Game, IsNew: true));
            else if (was != file.FileSizeBytes) changes.Add(new ContentChange(file.FileName, file.FileSizeBytes, ContentGroup.Game, IsNew: false));
        }
        return changes;
    }

    /// <summary>
    /// The extra files that are not in <paramref name="extraRoot"/>, or are there at another size: the same test the download uses to
    /// decide what to fetch (see <see cref="Storage.CacheService.EnsureDlcAsync"/>).
    /// </summary>
    public static IReadOnlyList<ContentChange> ExtraChanges(IReadOnlyList<RommRomFile> files, string extraRoot)
    {
        string root = Path.GetFullPath(extraRoot) + Path.DirectorySeparatorChar;
        List<ContentChange> changes = new();
        foreach (RommRomFile file in files)
        {
            string target = Path.GetFullPath(Path.Combine(extraRoot, RomFiles.ExtraRelativePath(file)));
            if (!target.StartsWith(root, StringComparison.Ordinal)) continue;   // never outside the folder
            ContentGroup group = RomFiles.IsUpdate(file) ? ContentGroup.Update : ContentGroup.Extra;
            if (!File.Exists(target)) changes.Add(new ContentChange(file.FileName, file.FileSizeBytes, group, IsNew: true));
            else if (new FileInfo(target).Length != file.FileSizeBytes) changes.Add(new ContentChange(file.FileName, file.FileSizeBytes, group, IsNew: false));
        }
        return changes;
    }

    /// <summary>The updates the RomM server holds for a PlayStation 3 game that RPCS3 does not have yet, as changes to list.</summary>
    public static IReadOnlyList<ContentChange> Ps3Changes(Ps3UpdateStatus status) => status.Pending
        .Where(p => p.ServerFile is not null)
        .Select(p => new ContentChange(p.ServerFile!.FileName, p.ServerFile.FileSizeBytes, ContentGroup.Update, IsNew: true))
        .ToList();
}
