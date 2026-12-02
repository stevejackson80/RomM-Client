using System.Buffers.Binary;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Reads which version of a game an Xbox 360 title update brings it to, from the patch files (<c>*.xexp</c>) inside the update. The package
/// header does not say: Pinball FX2's updates 2, 3 and 4 have the same file name and the same version there.
/// </summary>
public static class XexPatchVersion
{
    // A XEX2 header: the magic, a count of optional headers at 0x14, then (key, value) pairs from 0x18. Key 0x5FF is the "delta patch
    // descriptor", whose value is where in the file it is: its size, then the version it brings the game to, then the one it starts from.
    // Checked against Pinball FX2's four updates (0.0.0.1 to 0.0.1.1 ... 0.0.4.1; Xenia's log reports the same when it applies one).
    private const uint Magic = 0x58455832;            // "XEX2"
    private const uint DeltaPatchDescriptor = 0x5FF;
    private const int HeaderLimit = 0x10000;
    private const string GamePatch = "default.xexp";  // the game's own; other patches (for its libraries) may be numbered differently

    /// <summary>
    /// The version the patches at the top of an installed update bring the game to, packed as the console does (so a newer one is a
    /// larger number): what <c>default.xexp</c> says, or without one the highest any patch says. Null if none says.
    /// </summary>
    public static uint? ReadFolder(string folder)
    {
        uint? newest = null;
        string[] patches = [.. Directory.EnumerateFiles(folder).Where(p => IsPatch(p))];
        string[] game = [.. patches.Where(p => IsGamePatch(Path.GetFileName(p)))];
        foreach (string path in game.Length > 0 ? game : patches)
        {
            using (FileStream file = File.OpenRead(path))
            {
                byte[] start = new byte[(int)Math.Min(file.Length, HeaderLimit)];
                file.ReadExactly(start);
                newest = Newer(newest, Parse(start));
            }
        }
        return newest;
    }

    /// <summary>The same for an update still in its package, which must have passed <see cref="StfsPackage.Verify"/>.</summary>
    public static uint? Read(StfsPackage package)
    {
        uint? newest = null;
        StfsEntry[] patches = [.. package.ReadEntries().Where(e => !e.IsDirectory && e.ParentIndex == 0xFFFF && IsPatch(e.Name))];
        StfsEntry[] game = [.. patches.Where(p => IsGamePatch(p.Name))];
        foreach (StfsEntry entry in game.Length > 0 ? game : patches)
        {
            using (MemoryStream file = new())
            {
                // Only the start is copied: the header is there, and it is read the same way once the update is installed.
                package.CopyFile(entry with { Length = Math.Min(entry.Length, HeaderLimit) }, file);
                newest = Newer(newest, Parse(file.ToArray()));
            }
        }
        return newest;
    }

    private static bool IsPatch(string name) => name.EndsWith(".xexp", StringComparison.OrdinalIgnoreCase);

    private static bool IsGamePatch(string name) => string.Equals(name, GamePatch, StringComparison.OrdinalIgnoreCase);

    private static uint? Newer(uint? a, uint? b) => a is null || b > a ? b ?? a : a;

    private static uint? Parse(ReadOnlySpan<byte> start)
    {
        if (start.Length < 0x18 || BinaryPrimitives.ReadUInt32BigEndian(start) != Magic) return null;
        uint count = BinaryPrimitives.ReadUInt32BigEndian(start[0x14..]);
        for (int i = 0; i < count && 0x18 + (i + 1) * 8 <= start.Length; i++)
        {
            ReadOnlySpan<byte> pair = start[(0x18 + i * 8)..];
            if (BinaryPrimitives.ReadUInt32BigEndian(pair) != DeltaPatchDescriptor) continue;
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(pair[4..]);
            return offset <= (uint)(start.Length - 8) ? BinaryPrimitives.ReadUInt32BigEndian(start[((int)offset + 4)..]) : null;
        }
        return null;
    }
}
