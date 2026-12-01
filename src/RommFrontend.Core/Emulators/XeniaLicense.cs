using System.IO.Compression;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Xbox Live Arcade games in Xenia Canary. They check for a licence when they start. Xenia answers that check from its
/// <c>license_mask</c> setting (<c>[Content]</c> section), which is 0 ("no licences") unless set, so an arcade game would start as an
/// unlicensed trial. 1 gives it the first licence slot, which is what a bought copy has.
/// A game is an arcade game when it is a package (a "LIVE" or "PIRS" STFS file of content type 0xD0000), or when its files include the
/// <c>ArcadeInfo.xml</c> that arcade games are built with (an unpacked game, in a folder or a ZIP; a disc game never has one).
/// </summary>
public static class XeniaLicense
{
    /// <summary>The package content type of an Xbox Live Arcade game.</summary>
    public const uint ArcadeContent = 0x000D0000;

    /// <summary>The file an unpacked arcade game carries beside its <c>default.xex</c>.</summary>
    public const string ArcadeInfoFile = "ArcadeInfo.xml";

    /// <summary>
    /// True when <paramref name="path"/> is an Xbox Live Arcade game: a package file, a ZIP of either form, a folder of an unpacked game, or a
    /// file inside one (a game that is launched from its playlist or <c>default.xex</c>). A missing or unreadable path and a disc image are not.
    /// </summary>
    public static bool IsArcadeGame(string path)
    {
        try
        {
            if (Directory.Exists(path)) return HasArcadeInfo(path);
            if (!File.Exists(path)) return false;
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return ZipIsArcadeGame(path);
            return IsArcadePackage(path) || (Path.GetDirectoryName(path) is { Length: > 0 } folder && HasArcadeInfo(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return false; }
    }

    private static bool HasArcadeInfo(string folder) =>
        Directory.EnumerateFiles(folder, ArcadeInfoFile, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).Any();

    private static bool IsArcadePackage(string path)
    {
        using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            return IsArcadePackage(stream);
        }
    }

    /// <summary>True when the start of <paramref name="stream"/> is an arcade package's header.</summary>
    public static bool IsArcadePackage(Stream stream)
    {
        byte[] start = new byte[StfsPackage.StartLength];
        int read = 0;
        while (read < start.Length)
        {
            int n = stream.Read(start, read, start.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read == start.Length && StfsPackage.ReadHeader(start) is { } info && info.ContentType == ArcadeContent;
    }

    private static bool ZipIsArcadeGame(string path)
    {
        using (ZipArchive zip = ZipFile.OpenRead(path))
        {
            if (zip.Entries.Any(e => string.Equals(e.Name, ArcadeInfoFile, StringComparison.OrdinalIgnoreCase))) return true;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.Length < StfsPackage.StartLength) continue;
                using (Stream stream = entry.Open())
                {
                    if (IsArcadePackage(stream)) return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// Games that need a different mask than 1, by title ID. Pinball FX2 is free, with its tables sold as content, so it is given every
    /// licence (-1) to see whether that unlocks the tables; untried beyond that.
    /// </summary>
    private static readonly Dictionary<uint, string> MaskByTitle = new() { [0x58410A23] = "-1" };

    /// <summary>The title ID of a game's package, or of its <c>default.xex</c>; null when it can't be read.</summary>
    private static uint? TitleIdOf(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] start = new byte[StfsPackage.StartLength];
                    int read = 0;
                    while (read < start.Length)
                    {
                        int n = stream.Read(start, read, start.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read == start.Length && StfsPackage.ReadHeader(start) is { } info) return info.TitleId;
                }
            }
            return XboxDiscImage.TryReadTitleId(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Sets <c>license_mask</c> when the game being launched is an Xbox Live Arcade game: 1, or the mask its title needs. For any other
    /// game a value this set earlier (1, or one of those masks) is put back to 0, so a disc game does not keep it; any other value is left alone.
    /// </summary>
    public static void Apply(IniFile toml, string romPath)
    {
        if (IsArcadeGame(romPath))
        {
            string mask = TitleIdOf(romPath) is { } title && MaskByTitle.TryGetValue(title, out string? special) ? special : "1";
            toml.Set("Content", "license_mask", mask);
        }
        else if (toml.Get("Content", "license_mask")?.Trim() is { } current && (current == "1" || MaskByTitle.ContainsValue(current)))
            toml.Set("Content", "license_mask", "0");
    }
}
