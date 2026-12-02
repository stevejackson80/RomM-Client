using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// How an Xbox 360 game gets from what the server holds to something Xenia can start. Xenia starts a disc image (.iso), a
/// <c>default.xex</c>, or an Xbox Live Arcade package, and reads nothing else:
/// <list type="bullet">
/// <item>A ZIP is unpacked once beside where it was downloaded, and then removed to save the space. A ZIP holding an arcade package gives that
/// package; a ZIP of an unpacked game gives its <c>default.xex</c>.</item>
/// <item>A game kept as loose files is launched from the playlist (<c>.m3u</c>) the cache finds first, which RomM adds to a folder game and Xenia
/// cannot read ("Failed to launch target"), so the <c>default.xex</c> beside it is used.</item>
/// </list>
/// </summary>
public static class XeniaGames
{
    private const string ExtractedName = "game";

    /// <summary>Where a ZIP's contents are unpacked: a folder next to the ZIP, which goes when the game is removed from the cache.</summary>
    public static string ExtractedFolder(string zipPath) => Path.Combine(Path.GetDirectoryName(zipPath)!, ExtractedName);

    private static string NothingToStart(string zipName) =>
        $"{zipName} has no default.xex or Xbox Live Arcade package in it, so Xenia can't start it. Check the game's files on the server.";

    private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What Xenia should be given for a game the cache hands over: the package or <c>default.xex</c> from an unpacked ZIP; the
    /// <c>default.xex</c> beside a playlist (or in a folder below it); otherwise the path unchanged (a disc image, a package, or a ZIP not unpacked yet).
    /// </summary>
    public static string Resolve(string romPath)
    {
        if (IsZip(romPath))
        {
            string folder = ExtractedFolder(romPath);
            return Directory.Exists(folder) ? BootPath(folder) ?? romPath : romPath;
        }
        if (romPath.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(romPath) is { Length: > 0 } dir
            && FindXex(dir) is { } xex)
            return xex;
        return romPath;
    }

    /// <summary>The file to start in an unpacked game folder: its <c>default.xex</c> (the shallowest), else an arcade package, else null.</summary>
    public static string? BootPath(string folder)
    {
        try
        {
            if (FindXex(folder) is { } xex) return xex;
            // A package is at least as long as its header, so smaller files are not opened.
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(p => new FileInfo(p).Length >= StfsPackage.StartLength).OrderBy(p => p.Length).FirstOrDefault(IsPackage);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsPackage(string path)
    {
        try
        {
            using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                return XeniaLicense.IsArcadePackage(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // The shallowest file is the one with the shortest path.
    private static string? FindXex(string folder) =>
        Directory.EnumerateFiles(folder, "default.xex", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = true })
            .OrderBy(p => p.Length).FirstOrDefault();

    /// <summary>
    /// Unpacks a downloaded ZIP game next to itself (once), then removes the ZIP. A ZIP holding an arcade package gives just that package;
    /// any other ZIP is unpacked whole. A game that is not a ZIP needs nothing.
    /// </summary>
    public static Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        // ctx.RomPath is already resolved; a ZIP that still shows up here has not been unpacked.
        string zip = ctx.RomPath;
        // Unpacked earlier, but nothing in it can be started (only possible if its files were changed by hand): say so, as for a ZIP.
        if (IsZip(zip) && !File.Exists(zip) && Directory.Exists(ExtractedFolder(zip)) && BootPath(ExtractedFolder(zip)) is null)
            throw new InvalidDataException(NothingToStart(Path.GetFileName(zip)));
        if (!IsZip(zip) || !File.Exists(zip)) return Task.CompletedTask;
        return Task.Run(() =>
        {
            progress?.Report(("Unpacking the Xbox 360 game", double.NaN));
            string target = ExtractedFolder(zip);
            string partial = target + ".partial";
            if (Directory.Exists(partial)) Directory.Delete(partial, true);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            if (XeniaArcadePackage.FromZip(zip, partial, ct) is null) CacheService.ExtractArchive(zip, partial, ct);
            if (BootPath(partial) is null)
            {
                // Nothing Xenia can start: say so, and keep the ZIP rather than leave a game that fails with only Xenia's own message.
                Directory.Delete(partial, true);
                throw new InvalidDataException(NothingToStart(Path.GetFileName(zip)));
            }
            Directory.Move(partial, target);
            File.Delete(zip);   // the game now lives in the unpacked folder; keeping both would double the space it takes
        }, ct);
    }
}
