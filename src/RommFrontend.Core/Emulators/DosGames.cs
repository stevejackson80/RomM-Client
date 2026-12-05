using System.IO.Compression;
using System.Text.RegularExpressions;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// DOS games in DOSBox Pure, which mounts a game's ZIP as drive C:. A game sold by GOG keeps its files in one folder and comes with a DOSBox
/// setup (a ".conf" file) whose start lines mount that folder as C:, and the game's own settings expect that: Dungeon Keeper's KEEPER.CFG
/// says INSTALL_PATH=C:\. From the ZIP the folder is C:\DUNGEPER instead, so the game doesn't find its files and asks for its CD, although
/// DOSBox Pure has mounted the CD image (tried with the GOG release: from the ZIP it shows its "insert CD" picture; given the folder, it starts).
/// Such a ZIP is unpacked once beside the download and DOSBox Pure is given the game's folder, which it mounts as C: (and in which it finds
/// the CD image, as in a ZIP). The ZIP is kept, so the app still sees the download as it is on the server. Any other ZIP is started as it is.
/// </summary>
public static partial class DosGames
{
    /// <summary>The platform's slug.</summary>
    public const string Platform = "dos";

    /// <summary>The core DOS games are played in: the platform's core in <see cref="PlatformCatalog"/>.</summary>
    public static string Core => PlatformCatalog.DefaultCore(Platform)!;

    /// <summary>The largest DOSBox setup file read: a real one is a few kilobytes (Dungeon Keeper's is 1.2 KB).</summary>
    internal const long MaxConfBytes = 64 * 1024;

    /// <summary>Written into the unpacked folder last, naming the ZIP it came from, so a half-unpacked folder or one from an older download is never used.</summary>
    private const string StampName = ".unpacked-from";

    /// <summary>Where a ZIP is unpacked: a folder beside it, which goes when the game is removed from the cache.</summary>
    internal static string UnpackedRoot(string zipPath) => Path.Combine(Path.GetDirectoryName(zipPath)!, "unpacked");

    private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this launch is a DOS game in DOSBox Pure.</summary>
    public static bool Applies(LaunchContext ctx) =>
        PlatformCatalog.Canonical(ctx.PlatformSlug) == Platform && string.Equals(EmulatorCatalog.CoreName(ctx), Core, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What DOSBox Pure is given for a DOS game: the game's folder when its ZIP has been unpacked (see <see cref="PrepareAsync"/>) and not
    /// downloaded again since, otherwise the path unchanged.
    /// </summary>
    public static string Resolve(string platformSlug, string romPath)
    {
        if (PlatformCatalog.Canonical(platformSlug) != Platform || !IsZip(romPath) || !File.Exists(romPath)) return romPath;
        string root = UnpackedRoot(romPath);
        string stamp = Path.Combine(root, StampName);
        if (!File.Exists(stamp) || File.ReadAllText(stamp) != Stamp(romPath)) return romPath;
        return Directory.EnumerateDirectories(root).FirstOrDefault() ?? romPath;
    }

    /// <summary>What identifies a download: its size and when it was written (a new download from the server is a new file).</summary>
    private static string Stamp(string zipPath)
    {
        FileInfo info = new(zipPath);
        return $"{info.Length} {info.LastWriteTimeUtc.Ticks}";
    }

    /// <summary>
    /// The one folder a GOG game's ZIP keeps everything in, when a DOSBox setup directly inside it mounts that folder as C:; null for any
    /// other ZIP (files at the top, several folders, no such setup) or a file that isn't a ZIP.
    /// </summary>
    internal static string? GogFolder(string zipPath)
    {
        try
        {
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                string? top = null;
                bool mounted = false;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    int slash = name.IndexOf('/');
                    if (slash <= 0) return null;   // a file at the top: DOSBox Pure's C: is already what the game expects
                    string first = name[..slash];
                    if (first is "." or "..") return null;
                    if (top is null) top = first;
                    else if (!first.Equals(top, StringComparison.Ordinal)) return null;
                    string rest = name[(slash + 1)..];
                    if (!mounted && !rest.Contains('/') && rest.EndsWith(".conf", StringComparison.OrdinalIgnoreCase) && entry.Length <= MaxConfBytes)
                    {
                        using (StreamReader reader = new(entry.Open()))
                        {
                            mounted = MountsItsFolderAsC(reader.ReadToEnd());
                        }
                    }
                }
                return mounted ? top : null;
            }
        }
        catch (InvalidDataException) { return null; }   // not a ZIP after all: let DOSBox Pure say what it makes of it
    }

    /// <summary>
    /// True when a DOSBox setup's [autoexec] lines mount the setup's own folder as C:. GOG writes it as <c>mount C ".\"</c> (Dungeon Keeper)
    /// or <c>mount C ".."</c> (its setups that are started from a DOSBOX folder inside the game's).
    /// </summary>
    internal static bool MountsItsFolderAsC(string conf)
    {
        bool autoexec = false;
        foreach (string raw in conf.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) autoexec = line.Equals("[autoexec]", StringComparison.OrdinalIgnoreCase);
            else if (autoexec && MountC().IsMatch(line)) return true;
        }
        return false;
    }

    [GeneratedRegex("""^@?mount\s+c\s+"?\.\.?[\\/]?"?(\s|$)""", RegexOptions.IgnoreCase)]
    private static partial Regex MountC();

    /// <summary>
    /// Unpacks a GOG game's ZIP once, beside it, with the game's folder at the top of what is unpacked (see <see cref="Resolve"/>). Anything
    /// else needs nothing: another ZIP, a game already unpacked from this download, or a game the cache already unpacked.
    /// </summary>
    public static Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string zip = ctx.RomPath;   // already resolved: a ZIP here has not been unpacked since it was downloaded
        if (!IsZip(zip) || !File.Exists(zip) || GogFolder(zip) is not { } top) return Task.CompletedTask;
        return Task.Run(() =>
        {
            progress?.Report(("Unpacking the DOS game", double.NaN));
            string root = UnpackedRoot(zip);
            string partial = root + ".partial";
            if (Directory.Exists(partial)) Directory.Delete(partial, true);
            if (Directory.Exists(root)) Directory.Delete(root, true);
            CacheService.ExtractArchive(zip, partial, ct);
            Directory.CreateDirectory(root);
            // Named after the ZIP, so saves and states keep the name they have when the ZIP is started.
            Directory.Move(Path.Combine(partial, top), Path.Combine(root, Path.GetFileNameWithoutExtension(zip)));
            Directory.Delete(partial, true);
            File.WriteAllText(Path.Combine(root, StampName), Stamp(zip));
        }, ct);
    }
}
