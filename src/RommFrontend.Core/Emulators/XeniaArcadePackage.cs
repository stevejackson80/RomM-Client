using System.IO.Compression;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Finds the Xbox Live Arcade game among the files of a folder that RomM files wholly under "dlc". Some arcade games are kept on the server
/// as a folder holding only a dlc subfolder: the game's package in one ZIP and its extra packs in others. RomM then reports no game file,
/// so the package has to be picked out by what it is (a package of content type 0xD0000), and taken out of its ZIP, because Xenia is given
/// the package itself.
/// </summary>
public static class XeniaArcadePackage
{
    /// <summary>
    /// The path of the arcade package among the files under <paramref name="folder"/>, or null when there is none. A package inside a ZIP
    /// is copied into <paramref name="unpackTo"/> first (once: a copy of the right size is kept).
    /// </summary>
    public static string? Find(string folder, string unpackTo, CancellationToken ct = default)
    {
        if (!Directory.Exists(folder)) return null;
        foreach (string path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            if (Path.GetFileName(path).StartsWith('.')) continue;
            try
            {
                if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (FromZip(path, unpackTo, ct) is { } unpacked) return unpacked;
                }
                else if (XeniaLicense.IsArcadePackage(path)) return path;   // by its own header: a file beside an ArcadeInfo.xml is not the game for that
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { /* not readable: not the game */ }
        }
        return null;
    }

    /// <summary>Copies the arcade package out of a ZIP into <paramref name="unpackTo"/> and returns its path, or null when the ZIP holds none.</summary>
    public static string? FromZip(string zipPath, string unpackTo, CancellationToken ct)
    {
        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (entry.Name.Length == 0 || entry.Length < StfsPackage.StartLength) continue;
                using (Stream peek = entry.Open())
                {
                    if (!XeniaLicense.IsArcadePackage(peek)) continue;
                }
                string name = new string(entry.Name.Select(c => EmulatorSaves.IsUnsafeInFileName(c) ? '_' : c).ToArray());
                string target = Path.Combine(unpackTo, name);
                if (!File.Exists(target) || new FileInfo(target).Length != entry.Length)
                {
                    Directory.CreateDirectory(unpackTo);
                    string partial = target + ".part";
                    using (Stream input = entry.Open())
                    {
                        using (FileStream output = File.Create(partial))
                        {
                            input.CopyTo(output);
                        }
                    }
                    File.Move(partial, target, overwrite: true);
                }
                return target;
            }
        }
        return null;
    }
}
