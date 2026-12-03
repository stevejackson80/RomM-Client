using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Tests;

/// <summary>
/// Builds small Xbox 360 content packages (read-only STFS) for tests, so no real, copyrighted package has to be kept in the repository.
/// It lays the blocks out one after another, the way the format describes, without using the program's own position formulas.
/// </summary>
internal static class StfsTestPackage
{
    /// <summary>A file to put in a test package, with its folder and whether its blocks are scattered.</summary>
    public sealed record File(string Name, byte[] Data, string Folder = "", bool Chained = false);

    private const int Block = 0x1000;
    private const long FirstBlock = 0xB000;

    /// <summary>A file of <paramref name="length"/> bytes that differ from block to block.</summary>
    public static byte[] Bytes(int length, int seed)
    {
        byte[] b = new byte[length];
        for (int i = 0; i < length; i++) b[i] = (byte)(seed + i * 7 + i / 256);
        return b;
    }

    public static byte[] Build(IReadOnlyList<File> files, uint contentType = 2, uint titleId = 0x4D5307D1, string displayName = "Pack 1",
        string titleName = "Test Game", int extraBlocks = 0, IReadOnlyList<uint>? licences = null)
    {
        // The entries: folders first, then files. A file table entry is 0x40 bytes, 64 to a block.
        List<(string Name, bool Dir, File? File, int Parent)> entries = new();
        Dictionary<string, int> folderIndex = new();
        foreach (File? f in files.Where(f => f.Folder.Length > 0))
            if (!folderIndex.ContainsKey(f.Folder)) { folderIndex[f.Folder] = entries.Count; entries.Add((f.Folder, true, null, 0xFFFF)); }
        foreach (File f in files) entries.Add((f.Name, false, f, f.Folder.Length > 0 ? folderIndex[f.Folder] : 0xFFFF));

        int tableBlocks = (entries.Count + 63) / 64;
        List<byte[]> blocks = new();
        for (int i = 0; i < tableBlocks; i++) blocks.Add(new byte[Block]);
        Dictionary<int, int> next = new();           // chain pointers for files whose blocks are not in a row

        Dictionary<File, int> start = new();
        Dictionary<File, int> count = new();
        File[] chained = [.. files.Where(f => f.Chained)];
        foreach (File? f in files.Where(f => !f.Chained))
        {
            start[f] = blocks.Count;
            count[f] = Math.Max(1, (f.Data.Length + Block - 1) / Block);
            for (int i = 0; i < count[f]; i++) blocks.Add(Slice(f.Data, i));
        }
        // Chained files take turns, block by block, so each one's blocks are scattered.
        int rounds = chained.Length == 0 ? 0 : chained.Max(f => Math.Max(1, (f.Data.Length + Block - 1) / Block));
        Dictionary<File, int> last = new();
        for (int round = 0; round < rounds; round++)
            foreach (File f in chained)
            {
                int needed = Math.Max(1, (f.Data.Length + Block - 1) / Block);
                if (round >= needed) continue;
                int index = blocks.Count;
                blocks.Add(Slice(f.Data, round));
                if (round == 0) start[f] = index; else next[last[f]] = index;
                last[f] = index;
                count[f] = needed;
            }
        for (int i = 0; i < extraBlocks; i++) blocks.Add(Slice(Bytes(Block, 200 + i), 0));

        for (int e = 0; e < entries.Count; e++)
        {
            (string? name, bool dir, File? file, int parent) = entries[e];
            Span<byte> span = blocks[e / 64].AsSpan((e % 64) * 0x40, 0x40);
            Encoding.ASCII.GetBytes(name).CopyTo(span);
            span[0x28] = (byte)(name.Length | (dir ? 0x80 : 0) | (file is { Chained: false } ? 0x40 : 0));
            if (file is not null)
            {
                Le24(span, 0x2C, count[file]);
                Le24(span, 0x2F, start[file]);
                span[0x34] = (byte)(file.Data.Length >> 24); span[0x35] = (byte)(file.Data.Length >> 16);
                span[0x36] = (byte)(file.Data.Length >> 8); span[0x37] = (byte)file.Data.Length;
            }
            span[0x32] = (byte)(parent >> 8); span[0x33] = (byte)parent;
        }

        // The physical order: a level 0 table, its 170 blocks; after the first group the level 1 table; then the next groups.
        int total = blocks.Count;
        int groups = (total + 169) / 170;
        List<byte[]?> physical = new();
        byte[][] level0 = new byte[groups][];
        for (int g = 0; g < groups; g++)
        {
            byte[] table = new byte[Block];
            for (int i = 0; i < 170 && g * 170 + i < total; i++)
            {
                int n = g * 170 + i;
                SHA1.HashData(blocks[n]).CopyTo(table, i * 0x18);
                table[i * 0x18 + 0x14] = 0x80;
                int nx = next.TryGetValue(n, out int v) ? v : 0xFFFFFF;
                table[i * 0x18 + 0x15] = (byte)(nx >> 16); table[i * 0x18 + 0x16] = (byte)(nx >> 8); table[i * 0x18 + 0x17] = (byte)nx;
            }
            level0[g] = table;
        }
        byte[] level1 = new byte[Block];
        for (int g = 0; g < groups; g++) SHA1.HashData(level0[g]).CopyTo(level1, g * 0x18);
        for (int g = 0; g < groups; g++)
        {
            physical.Add(level0[g]);
            for (int i = 0; i < 170 && g * 170 + i < total; i++) physical.Add(blocks[g * 170 + i]);
            if (g == 0 && groups > 1) physical.Add(level1);
        }

        byte[] header = new byte[FirstBlock];
        Encoding.ASCII.GetBytes("LIVE").CopyTo(header, 0);
        Be32(header, 0x340, 0xAD0E);
        Be32(header, 0x344, contentType);
        Be32(header, 0x360, titleId);
        Encoding.BigEndianUnicode.GetBytes(displayName).CopyTo(header, 0x411);
        Encoding.BigEndianUnicode.GetBytes(titleName).CopyTo(header, 0x1691);
        header[0x379] = 0x24;
        header[0x37B] = 1;                                   // read-only
        header[0x37C] = (byte)tableBlocks; header[0x37D] = (byte)(tableBlocks >> 8);
        SHA1.HashData(groups > 1 ? level1 : level0[0]).CopyTo(header, 0x381);
        Be32(header, 0x395, (uint)total);
        Be32(header, 0x399, 0);
        // Up to 16 licences of 16 bytes: who it is for (all ones: anyone), the licence bits, and flags left at zero.
        for (int i = 0; i < (licences?.Count ?? 0); i++)
        {
            header.AsSpan(0x22C + i * 0x10, 8).Fill(0xFF);
            Be32(header, 0x22C + i * 0x10 + 8, licences![i]);
        }
        SHA1.HashData(header.AsSpan(0x344)).CopyTo(header, 0x32C);

        using (MemoryStream output = new())
        {
            output.Write(header);
            foreach (byte[]? p in physical) output.Write(p!);
            return output.ToArray();
        }
    }

    /// <summary>Recomputes the header's own checksum after a test changed something in it.</summary>
    public static void FixHeaderHash(byte[] package) => SHA1.HashData(package.AsSpan(0x344, (int)FirstBlock - 0x344)).CopyTo(package, 0x32C);

    private static byte[] Slice(byte[] data, int index)
    {
        byte[] block = new byte[Block];
        int from = index * Block;
        if (from < data.Length) Array.Copy(data, from, block, 0, Math.Min(Block, data.Length - from));
        return block;
    }

    private static void Be32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Le24(Span<byte> b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); }
}
