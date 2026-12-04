using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>Which Xenia Canary is installed, as far as the app needs to know: how it reads installed content, and which switches it takes.</summary>
public static partial class XeniaBuild
{
    // "[XContent] Allow loading of content directly from packages" (b11458e, 24 August 2026). Earlier builds list only unpacked
    // folders; later ones lose the licence of a folder after opening it once (xcontent_package_directory.cc, read at 60622f44).
    private static readonly DateTime FirstPackageBuild = new(2026, 8, 24);

    // "[XConfig] Implementation of XConfig" (99ea6da, 19 May 2026) removed --user_language and --internal_display_resolution.
    private static readonly DateTime FirstXConfigBuild = new(2026, 5, 19);

    // A program is some 20 MB and is asked about more than once at each start, so the date found in it is kept.
    private static readonly ConcurrentDictionary<(string Path, DateTime Written, long Length), DateTime?> Dates = new();

    /// <summary>Whether the program at <paramref name="exePath"/> takes a pack as its package file; one that names no date is taken to.</summary>
    public static bool ReadsPackageFiles(string exePath) => BuiltOn(exePath) >= FirstPackageBuild;

    /// <summary>Whether the program at <paramref name="exePath"/> is one that dropped some option switches (see <see cref="FitArguments"/>).</summary>
    public static bool HasChangedSwitches(string exePath) => BuiltOn(exePath) >= FirstXConfigBuild;

    // The build date a program names ("canary_experimental@60622f44f on Dec  2 2026"), or null when there is no program to read.
    // One that names none counts as newest: what the app installs is current, so a changed marker is likelier than an old build.
    private static DateTime? BuiltOn(string exePath)
    {
        try
        {
            FileInfo file = new(exePath);
            if (!file.Exists) return null;
            // Linux's AppRun is a link to the program: its own date and size don't change with it.
            if (file.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target) file = target;
            return Dates.GetOrAdd((file.FullName, file.LastWriteTimeUtc, file.Length), key => FindDate(File.ReadAllBytes(key.Path)) ?? DateTime.MaxValue);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static DateTime? FindDate(ReadOnlySpan<byte> rest)
    {
        ReadOnlySpan<byte> marker = "canary_experimental@"u8;
        for (int at = rest.IndexOf(marker); at >= 0; at = rest.IndexOf(marker))
        {
            rest = rest[(at + marker.Length)..];
            string text = Encoding.Latin1.GetString(rest[..Math.Min(rest.Length, 40)]);
            int on = text.IndexOf(" on ", StringComparison.Ordinal);
            if (on >= 0 && text.Length >= on + 15 && DateTime.TryParseExact(text.Substring(on + 4, 11), "MMM d yyyy",
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime built))
                return built;
        }
        return null;
    }

    /// <summary>
    /// The player's option switches as the installed build takes them. A current build refuses to start with one it doesn't know,
    /// and no longer has --user_language (the language is in its xconfig.settings) or --internal_display_resolution, whose sizes it
    /// takes as a custom width and height instead (graphics_system.cc, read at 60622f44). A size the app doesn't offer is left off.
    /// </summary>
    public static string FitArguments(string arguments, bool currentBuild)
    {
        if (!currentBuild) return arguments;
        string fitted = DisplayResolution().Replace(arguments, match => match.Groups[1].Value switch
        {
            "0" => Size(640, 480),
            "8" => Size(1280, 720),
            "16" => Size(1920, 1080),
            _ => "",
        });
        fitted = Language().Replace(fitted, "");
        return fitted.Trim();
    }

    private static string Size(int width, int height) =>
        $"--custom_internal_display_resolution_x={width} --custom_internal_display_resolution_y={height}";

    [GeneratedRegex(@"--internal_display_resolution[= ](\d+)")]
    private static partial Regex DisplayResolution();

    [GeneratedRegex(@"--user_(language|country)(?:[= ](?!--)\S+)?\s*")]
    private static partial Regex Language();
}
