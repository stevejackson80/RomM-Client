namespace RommFrontend.Core.Emulators;

/// <summary>
/// Downloadable content for PSP games. On a real PSP a content pack is a folder: one that holds a PARAM.PBP lives in PSP/GAME,
/// one that holds a PARAM.SFO (a pack made like a save game, as WipEout's are) in PSP/SAVEDATA. PPSSPP uses the same folders
/// in its memory stick, so the packs found in the game's downloaded dlc folder (as they are, or inside a ZIP) are copied there.
/// </summary>
public static class PpssppDlc
{
    private static string MemoryStick(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "memstick", "PSP");

    /// <summary>The folders under <paramref name="root"/> that are content packs (they hold a PARAM.SFO or PARAM.PBP), however deep they sit.</summary>
    public static IReadOnlyList<string> FindPacks(string root)
    {
        var packs = new List<string>();
        void Walk(string dir)
        {
            if (IsPack(dir)) { packs.Add(dir); return; }   // a pack's own folders are part of it
            foreach (var sub in Directory.EnumerateDirectories(dir)) Walk(sub);
        }
        if (Directory.Exists(root)) Walk(root);
        return packs;
    }

    private static bool IsPack(string dir) => HasFile(dir, "PARAM.SFO") || HasFile(dir, "PARAM.PBP");

    private static bool HasFile(string dir, string name) =>
        Directory.EnumerateFiles(dir).Any(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Where on the memory stick a pack belongs: PSP/GAME if it has a PARAM.PBP, else PSP/SAVEDATA.</summary>
    public static string TargetFor(LaunchContext ctx, string pack) =>
        Path.Combine(MemoryStick(ctx), HasFile(pack, "PARAM.PBP") ? "GAME" : "SAVEDATA", Path.GetFileName(pack));

    /// <summary>Copies every content pack in <paramref name="dlcDir"/> to the memory stick; a pack that is already there, unchanged, is left alone.</summary>
    public static async Task InstallAsync(LaunchContext ctx, string dlcDir, CancellationToken ct)
    {
        if (!Directory.Exists(dlcDir)) return;

        // ZIPs are unpacked beside themselves (once), so a pack can come as an archive.
        foreach (var zip in Directory.EnumerateFiles(dlcDir, "*.zip", SearchOption.AllDirectories).ToList())
        {
            var unpacked = Path.Combine(Path.GetDirectoryName(zip)!, Path.GetFileNameWithoutExtension(zip) + ".unpacked");
            if (Directory.Exists(unpacked)) continue;
            var partial = unpacked + ".partial";
            if (Directory.Exists(partial)) Directory.Delete(partial, true);
            await Task.Run(() => Storage.CacheService.ExtractArchive(zip, partial, ct), ct);
            Directory.Move(partial, unpacked);
        }

        foreach (var pack in FindPacks(dlcDir))
        {
            ct.ThrowIfCancellationRequested();
            var target = TargetFor(ctx, pack);
            if (SameContent(pack, target)) continue;
            CopyDirectory(pack, target);
        }
    }

    private static bool SameContent(string from, string to)
    {
        if (!Directory.Exists(to)) return false;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var other = Path.Combine(to, Path.GetRelativePath(from, file));
            if (!File.Exists(other) || new FileInfo(other).Length != new FileInfo(file).Length) return false;
        }
        return true;
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
