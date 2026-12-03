using System.Globalization;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>Which Xenia Canary is installed, as far as the app needs to know: how it reads installed downloadable content.</summary>
public static class XeniaBuild
{
    // The last build in xenia-canary/xenia-canary-releases (02d2cb5). It only lists unpacked folders. Builds from
    // xenia-canary/xenia-canary read the package file itself, and lose the licence of a folder after opening it once
    // (xcontent_package_directory.cc, read at 60622f44; package files tried with that build on Windows).
    private static readonly DateTime LastFolderBuild = new(2026, 3, 24);

    /// <summary>
    /// Whether the program at <paramref name="exePath"/> takes a pack as its package file. Its build date is read from the program
    /// ("canary_experimental@60622f44f on Dec  2 2026"); one that can't be read counts as an older build.
    /// </summary>
    public static bool ReadsPackageFiles(string exePath)
    {
        byte[] program;
        try
        {
            if (!File.Exists(exePath)) return false;
            program = File.ReadAllBytes(exePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }

        ReadOnlySpan<byte> rest = program;
        ReadOnlySpan<byte> marker = "canary_experimental@"u8;
        for (int at = rest.IndexOf(marker); at >= 0; at = rest.IndexOf(marker))
        {
            rest = rest[(at + marker.Length)..];
            string text = Encoding.Latin1.GetString(rest[..Math.Min(rest.Length, 40)]);
            int on = text.IndexOf(" on ", StringComparison.Ordinal);
            if (on >= 0 && text.Length >= on + 15 && DateTime.TryParseExact(text.Substring(on + 4, 11), "MMM d yyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime built))
                return built > LastFolderBuild;
        }
        return false;
    }
}
