namespace RommFrontend.Core.Emulators;

/// <summary>
/// Xbox Live Arcade games in Xenia Canary. They come as a single package (a "LIVE" or "PIRS" STFS file of content type 0xD0000) and
/// check for a licence when they start. Xenia answers that check from its <c>license_mask</c> setting (<c>[Content]</c> section),
/// which is 0 ("no licences") unless set, so an arcade game would start as an unlicensed trial. 1 gives it the first licence slot, which is
/// what a bought copy has.
/// </summary>
public static class XeniaLicense
{
    /// <summary>The package content type of an Xbox Live Arcade game.</summary>
    public const uint ArcadeContent = 0x000D0000;

    /// <summary>True when the file at <paramref name="path"/> is an Xbox Live Arcade package. A missing or unreadable file, a disc image and a folder are not.</summary>
    public static bool IsArcadeGame(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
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
                return read == start.Length && StfsPackage.ReadHeader(start) is { } info && info.ContentType == ArcadeContent;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Sets <c>license_mask</c> to 1 when the game being launched is an Xbox Live Arcade game. For any other game a value this set earlier
    /// is put back to 0, so a disc game does not keep it; a value the player chose (anything but 1) is left alone.
    /// </summary>
    public static void Apply(IniFile toml, string romPath)
    {
        if (IsArcadeGame(romPath)) toml.Set("Content", "license_mask", "1");
        else if (toml.Get("Content", "license_mask")?.Trim() == "1") toml.Set("Content", "license_mask", "0");
    }
}
