using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Reads the title ID of an Xbox 360 game (the 8 hex digits Xenia files its saves and downloadable content under, such as 4D5307D1 for
/// Project Gotham Racing 3) from the game itself: from <c>default.xex</c> inside a disc image (an ".iso"), from a folder holding
/// <c>default.xex</c>, or from a ".xex" file. Games in other forms (Games on Demand, for one) give null, which means "not known".
/// </summary>
public static class XboxDiscImage
{
    private const int SectorSize = 2048;
    private const string VolumeMagic = "MICROSOFT*XBOX*MEDIA";
    private const uint ExecutionInfoKey = 0x00040006;

    // Where the game's file system starts in the image: at the start for a trimmed image, otherwise after the video partition,
    // which is a different size for each disc layout (XGD3, XGD2 and XGD1).
    private static readonly long[] PartitionOffsets = [0x0, 0x2080000, 0xFD90000, 0x18300000];

    /// <summary>The title ID, or null when it can't be read.</summary>
    public static uint? TryReadTitleId(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                string? xex = Directory.EnumerateFiles(path, "default.xex", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = false }).FirstOrDefault();
                return xex is null ? null : TitleIdFromXex(File.ReadAllBytes(xex).AsSpan(0, (int)Math.Min(new FileInfo(xex).Length, 0x10000)));
            }
            if (!File.Exists(path)) return null;
            using (FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] magic = new byte[4];
                if (Read(stream, 0, magic) == 4 && Encoding.ASCII.GetString(magic) == "XEX2")
                    return TitleIdFromXex(ReadAll(stream, 0, 0x10000));
                return TitleIdFromImage(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { return null; }
    }

    private static uint? TitleIdFromImage(FileStream stream)
    {
        foreach (long partition in PartitionOffsets)
        {
            byte[] descriptor = new byte[SectorSize];
            if (Read(stream, partition + 32L * SectorSize, descriptor) < descriptor.Length) continue;
            if (Encoding.ASCII.GetString(descriptor, 0, VolumeMagic.Length) != VolumeMagic) continue;

            uint rootSector = LittleEndian32(descriptor, 0x14);
            uint rootSize = LittleEndian32(descriptor, 0x18);
            if (rootSize == 0 || rootSize > 0x400000) return null;
            byte[] table = new byte[rootSize];
            if (Read(stream, partition + (long)rootSector * SectorSize, table) < table.Length) return null;

            (uint sector, uint size) = FindFile(table, "default.xex");
            if (size == 0) return null;
            return TitleIdFromXex(ReadAll(stream, partition + (long)sector * SectorSize, Math.Min(size, 0x10000u)));
        }
        return null;
    }

    /// <summary>Finds a file in a directory table: a binary tree of entries (left, right, first sector, size, flags, name length, name).</summary>
    private static (uint Sector, uint Size) FindFile(byte[] table, string name)
    {
        Stack<int> pending = new();
        HashSet<int> seen = new();
        pending.Push(0);
        while (pending.Count > 0)
        {
            int offset = pending.Pop() * 4;
            if (offset < 0 || offset + 14 > table.Length || !seen.Add(offset)) continue;
            int left = table[offset] | (table[offset + 1] << 8);
            int right = table[offset + 2] | (table[offset + 3] << 8);
            if (left == 0xFFFF && right == 0xFFFF) continue;   // the padding at the end of a table
            uint sector = LittleEndian32(table, offset + 4);
            uint size = LittleEndian32(table, offset + 8);
            byte nameLength = table[offset + 13];
            if (offset + 14 + nameLength > table.Length) continue;
            string entryName = Encoding.ASCII.GetString(table, offset + 14, nameLength);
            if (entryName.Equals(name, StringComparison.OrdinalIgnoreCase)) return (sector, size);
            if (left != 0) pending.Push(left);
            if (right != 0) pending.Push(right);
        }
        return (0, 0);
    }

    /// <summary>The title ID in a game's executable: the "execution info" optional header, whose fourth number is the title ID.</summary>
    private static uint? TitleIdFromXex(ReadOnlySpan<byte> xex)
    {
        if (xex.Length < 0x18 || Encoding.ASCII.GetString(xex[..4]) != "XEX2") return null;
        uint count = BigEndian32(xex, 0x14);
        if (count > 0x100) return null;
        for (int i = 0; i < count; i++)
        {
            int at = 0x18 + i * 8;
            if (at + 8 > xex.Length) return null;
            if (BigEndian32(xex, at) != ExecutionInfoKey) continue;
            int info = (int)BigEndian32(xex, at + 4);
            return info >= 0 && info + 0x10 <= xex.Length ? BigEndian32(xex, info + 12) : null;
        }
        return null;
    }

    private static uint LittleEndian32(byte[] b, int o) => b[o] | ((uint)b[o + 1] << 8) | ((uint)b[o + 2] << 16) | ((uint)b[o + 3] << 24);

    private static uint BigEndian32(ReadOnlySpan<byte> b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];

    private static int Read(Stream s, long offset, byte[] buffer)
    {
        if (offset < 0 || offset >= s.Length) return 0;
        s.Seek(offset, SeekOrigin.Begin);
        int total = 0;
        while (total < buffer.Length)
        {
            int n = s.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static byte[] ReadAll(Stream s, long offset, long length)
    {
        byte[] buffer = new byte[Math.Max(0, Math.Min(length, Math.Max(0, s.Length - offset)))];
        int read = Read(s, offset, buffer);
        return read == buffer.Length ? buffer : buffer[..read];
    }
}
