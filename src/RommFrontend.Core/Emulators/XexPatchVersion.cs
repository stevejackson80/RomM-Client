using System.Buffers.Binary;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Reads which version of a game an Xbox 360 title update brings it to, from the <c>default.xexp</c> inside the update. The package
/// itself does not say: Pinball FX2's updates 2, 3 and 4 have the same file name and the same version in their package headers.
/// </summary>
public static class XexPatchVersion
{
    // A XEX2 header: the magic, a count of optional headers at 0x14, then (key, value) pairs from 0x18. Key 0x5FF is the "delta patch
    // descriptor", whose value is where in the file it is: its size, then the version it brings the game to, then the one it starts from.
    // Checked against Pinball FX2's four updates (0.0.0.1 to 0.0.1.1 ... 0.0.4.1, which is what Xenia's log reports when it applies one).
    private const uint Magic = 0x58455832;            // "XEX2"
    private const uint DeltaPatchDescriptor = 0x5FF;
    private const int HeaderLimit = 0x10000;

    /// <summary>
    /// The version <paramref name="xexpPath"/> patches the game to, packed as the console does (so a newer one is a larger number),
    /// or null if the file is missing or does not say.
    /// </summary>
    public static uint? Read(string xexpPath)
    {
        if (!File.Exists(xexpPath)) return null;
        using (FileStream file = File.OpenRead(xexpPath))
        {
            byte[] start = new byte[(int)Math.Min(file.Length, HeaderLimit)];
            file.ReadExactly(start);
            return Parse(start);
        }
    }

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
