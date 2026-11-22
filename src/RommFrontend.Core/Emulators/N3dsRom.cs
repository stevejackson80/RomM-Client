namespace RommFrontend.Core.Emulators;

/// <summary>Reads just enough of a Nintendo 3DS game file to tell whether it is encrypted.</summary>
public static class N3dsRom
{
    private const int NcchMagicOffset = 0x100;
    private const int NcchFlagsOffset = 0x188;   // 8 flag bytes; byte 7 holds the crypto bits
    private const byte NoCrypto = 0x04;

    /// <summary>
    /// True when the game's main program is encrypted (so the emulator needs the console's keys), false when it is
    /// decrypted, and null when the format isn't one this can read (.cia, .3dsx, ...) or the file is unreadable.
    /// </summary>
    public static bool? IsEncrypted(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            using (FileStream f = File.OpenRead(path))
            {
                long ncchStart;
                if (ext is ".3ds" or ".cci")
                {
                    // NCSD cartridge image: partition 0 (the game) starts at the offset in the partition table, in 0x200-byte units.
                    byte[] header = new byte[0x200];
                    if (f.Read(header, 0, header.Length) != header.Length || !Magic(header, NcchMagicOffset, "NCSD")) return null;
                    ncchStart = BitConverter.ToUInt32(header, 0x120) * 0x200L;
                }
                else if (ext == ".cxi")
                {
                    ncchStart = 0;
                }
                else return null;

                byte[] ncch = new byte[0x200];
                f.Seek(ncchStart, SeekOrigin.Begin);
                if (f.Read(ncch, 0, ncch.Length) != ncch.Length || !Magic(ncch, NcchMagicOffset, "NCCH")) return null;
                return (ncch[NcchFlagsOffset + 7] & NoCrypto) == 0;
            }
        }
        catch (IOException) { return null; }
    }

    /// <summary>The game's title ID (e.g. 0x000400000007AF00), which names its save and state files; null if it can't be read.</summary>
    public static ulong? ProgramId(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            using (FileStream f = File.OpenRead(path))
            {
                long ncchStart = 0;
                if (ext is ".3ds" or ".cci")
                {
                    byte[] header = new byte[0x200];
                    if (f.Read(header, 0, header.Length) != header.Length || !Magic(header, NcchMagicOffset, "NCSD")) return null;
                    ncchStart = BitConverter.ToUInt32(header, 0x120) * 0x200L;
                }
                else if (ext != ".cxi") return null;

                byte[] ncch = new byte[0x200];
                f.Seek(ncchStart, SeekOrigin.Begin);
                if (f.Read(ncch, 0, ncch.Length) != ncch.Length || !Magic(ncch, NcchMagicOffset, "NCCH")) return null;
                return BitConverter.ToUInt64(ncch, 0x118);
            }
        }
        catch (IOException) { return null; }
    }

    private static bool Magic(byte[] data, int offset, string text) =>
        text.Select((c, i) => data[offset + i] == (byte)c).All(x => x);
}
