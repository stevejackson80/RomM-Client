using System.Text;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// How a PlayStation 3 game gets from what the server holds to something RPCS3 can start. A game is usually kept as one ZIP
/// holding the game's folder structure (<c>PS3_GAME/USRDIR/EBOOT.BIN</c> and so on). RPCS3 boots a folder, not a ZIP, so the
/// ZIP is unpacked once beside where it was downloaded (and removed, to save the space), and the game's folder is what RPCS3
/// is pointed at. An ISO is passed through as it is.
/// </summary>
public static class Rpcs3Games
{
    private const string ExtractedName = "game";

    /// <summary>Where a ZIP's contents are unpacked: a folder next to the ZIP, which goes when the game is removed from the cache.</summary>
    public static string ExtractedFolder(string zipPath) => Path.Combine(Path.GetDirectoryName(zipPath)!, ExtractedName);

    private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What RPCS3 should be given for a game the cache hands over: the game folder (or EBOOT.BIN, or ISO) found in the unpacked
    /// ZIP; for a game already unpacked into the cache (some servers do that), the folder that holds its PS3_GAME; otherwise
    /// the path unchanged (an ISO, or a ZIP that has not been unpacked yet).
    /// </summary>
    public static string Resolve(string romPath)
    {
        if (IsZip(romPath))
        {
            string folder = ExtractedFolder(romPath);
            return Directory.Exists(folder) ? BootPath(folder) ?? folder : romPath;
        }

        // A file somewhere inside an already unpacked game: climb to the folder that has (or is) PS3_GAME.
        for (string? dir = Path.GetDirectoryName(romPath); !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
        {
            if (Path.GetFileName(dir).Equals("PS3_GAME", StringComparison.OrdinalIgnoreCase)) return Path.GetDirectoryName(dir)!;
            if (Directory.Exists(Path.Combine(dir, "PS3_GAME"))) return dir;
            if (Path.GetFileName(dir).Equals("content", StringComparison.OrdinalIgnoreCase)) break;   // the cache's own folder: stop
        }
        return romPath;
    }

    /// <summary>The path to boot within an unpacked game, or null when nothing in it looks like a PlayStation 3 game.</summary>
    public static string? BootPath(string root)
    {
        // A disc game: the folder that contains PS3_GAME.
        string? disc = Directory.EnumerateDirectories(root, "PS3_GAME", SearchOption.AllDirectories).FirstOrDefault();
        if (disc is not null) return Path.GetDirectoryName(disc);

        // A game from the PlayStation Store: the folder that contains USRDIR (and PARAM.SFO).
        string? usr = Directory.EnumerateDirectories(root, "USRDIR", SearchOption.AllDirectories)
            .FirstOrDefault(d => File.Exists(Path.Combine(d, "EBOOT.BIN")));
        if (usr is not null) return Path.GetDirectoryName(usr);

        string? iso = Directory.EnumerateFiles(root, "*.iso", SearchOption.AllDirectories).FirstOrDefault();
        if (iso is not null) return iso;
        return Directory.EnumerateFiles(root, "EBOOT.BIN", SearchOption.AllDirectories).FirstOrDefault();
    }

    /// <summary>Unpacks a downloaded ZIP game next to itself (once), then removes the ZIP. A game that is not a ZIP needs nothing.</summary>
    public static Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        // ctx.RomPath is already resolved; a ZIP that still shows up here has not been unpacked.
        string zip = ctx.RomPath;
        if (!IsZip(zip) || !File.Exists(zip)) return Task.CompletedTask;
        return Task.Run(() =>
        {
            progress?.Report(("Unpacking the PS3 game", double.NaN));
            string target = ExtractedFolder(zip);
            string partial = target + ".partial";
            if (Directory.Exists(partial)) Directory.Delete(partial, true);
            if (Directory.Exists(target)) Directory.Delete(target, true);
            CacheService.ExtractArchive(zip, partial, ct);
            Directory.Move(partial, target);
            File.Delete(zip);   // the game now lives in the unpacked folder; keeping both would double the space it takes
        }, ct);
    }

    /// <summary>The game's 9-character title ID (for example "BLUS30443"), from its PARAM.SFO (in a game folder or inside an ISO), or null when it can't be found.</summary>
    public static string? TitleId(string bootPath) => ParamString(bootPath, "TITLE_ID");

    /// <summary>The version of the game as it came on the disc (for example "02.00"), from its PARAM.SFO, or null when it can't be found.</summary>
    public static string? AppVersion(string bootPath) => ParamString(bootPath, "APP_VER");

    private static string? ParamString(string bootPath, string key)
    {
        // A disc image: read the PARAM.SFO from inside it.
        if (File.Exists(bootPath) && bootPath.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
            return Iso9660.ReadFile(bootPath, "PS3_GAME/PARAM.SFO") is { } inside ? Sfo.ReadString(inside, key) : null;

        string? sfo = new[] { Path.Combine(bootPath, "PS3_GAME", "PARAM.SFO"), Path.Combine(bootPath, "PARAM.SFO") }.FirstOrDefault(File.Exists);
        return sfo is null ? null : Sfo.ReadString(sfo, key);
    }
}

/// <summary>Reads text values from a PlayStation PARAM.SFO file (a small binary table of key/value pairs).</summary>
public static class Sfo
{
    public static string? ReadString(string path, string key)
    {
        try { return ReadString(File.ReadAllBytes(path), key); }
        catch (IOException) { return null; }
    }

    public static string? ReadString(byte[] data, string key)
    {
        // Header: "\0PSF", version, key table offset, data table offset, entry count; then 16-byte entries.
        if (data.Length < 20 || data[0] != 0 || data[1] != 'P' || data[2] != 'S' || data[3] != 'F') return null;
        int keyTable = (int)BitConverter.ToUInt32(data, 8);
        int dataTable = (int)BitConverter.ToUInt32(data, 12);
        int count = (int)BitConverter.ToUInt32(data, 16);
        for (int i = 0; i < count; i++)
        {
            int entry = 20 + i * 16;
            if (entry + 16 > data.Length) return null;
            ushort keyOffset = BitConverter.ToUInt16(data, entry);
            int length = (int)BitConverter.ToUInt32(data, entry + 4);
            int valueOffset = (int)BitConverter.ToUInt32(data, entry + 12);
            int start = keyTable + keyOffset;
            int end = Array.IndexOf(data, (byte)0, start);
            if (start < 0 || end < 0 || Encoding.ASCII.GetString(data, start, end - start) != key) continue;

            int from = dataTable + valueOffset;
            if (from < 0 || from + length > data.Length) return null;
            int stop = Array.IndexOf(data, (byte)0, from, length);
            return Encoding.UTF8.GetString(data, from, (stop < 0 ? length : stop - from));
        }
        return null;
    }
}
