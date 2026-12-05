using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// RetroArch reads its command line in the system's ANSI code page, so a game whose path has a letter outside plain
/// ASCII (Pokémon, Pokémon Emerald, ...) is not found and RetroArch exits at once. This gives it a path it can read.
/// </summary>
public static class AsciiLaunchPath
{
    public static bool IsAscii(string s) => s.All(c => c < 128);

    /// <summary>"Pokémon Emerald Version.gba" becomes "Pokemon Emerald Version.gba"; anything left over becomes "_".</summary>
    public static string AsciiName(string name)
    {
        StringBuilder sb = new(name.Length);
        foreach (char c in name.Normalize(NormalizationForm.FormD))
        {
            if (c < 128) sb.Append(c);
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append('_');
        }
        return sb.ToString();
    }

    /// <summary>
    /// The path to hand the emulator: the same path if it is already plain ASCII, otherwise an ASCII-named hard link
    /// (or copy) of the file beside it, otherwise the short 8.3 form. Throws with a clear message if none is possible.
    /// </summary>
    public static string Resolve(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;   // only the Windows build of RetroArch chokes on non-ASCII paths
        if (IsAscii(path)) return path;

        string dir = Path.GetDirectoryName(path) ?? "";
        if (IsAscii(dir) && File.Exists(path))
        {
            // Same folder, so a .cue still finds its .bin files next to it.
            string alias = Path.Combine(dir, AsciiName(Path.GetFileName(path)));
            if (File.Exists(alias) && new FileInfo(alias).Length == new FileInfo(path).Length) return alias;
            if (File.Exists(alias)) File.Delete(alias);
            if (CreateHardLink(alias, path, IntPtr.Zero)) return alias;     // free: no second copy on disk
            try { File.Copy(path, alias, overwrite: true); return alias; }
            catch (IOException) { /* fall through to the short name */ }
        }

        string? shortPath = ShortPath(path);
        if (shortPath is not null && IsAscii(shortPath)) return shortPath;

        throw new InvalidOperationException(
            "RetroArch can't open files whose path contains accented or non-English characters, and this one can't be shortened. " +
            "Move the app's data folder to a path with plain letters only.");
    }

    /// <summary>The short 8.3 form Windows gives this existing path; null on Linux, when the path is already plain letters, or when the drive keeps no short names.</summary>
    public static string? ShortPathOf(string path) =>
        OperatingSystem.IsWindows() && !IsAscii(path) && ShortPath(path) is { } s && IsAscii(s) ? s : null;

    /// <summary>
    /// The long form of an existing path that may be in short 8.3 form (what <see cref="Resolve"/> hands over when it can't make a plain-letter
    /// link: every long part of the path is shortened, plain-letter ones too). The path unchanged on Linux, or when Windows can't tell.
    /// </summary>
    public static string LongPathOf(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;
        StringBuilder sb = new(1024);
        uint n = GetLongPathName(path, sb, sb.Capacity);
        return n > 0 && n < sb.Capacity ? sb.ToString() : path;
    }

    private static string? ShortPath(string path)
    {
        StringBuilder sb = new(520);
        uint n = GetShortPathName(path, sb, sb.Capacity);
        return n > 0 && n < sb.Capacity ? sb.ToString() : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, int bufferSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, int bufferSize);
}
