using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Tests;

/// <summary>
/// Builds small Xbox 360 content packages (read-only STFS) for tests, so no real, copyrighted package has to be kept in the repository.
/// It lays the blocks out one after another, the way the format describes, without using the program's own position formulas.
/// </summary>
internal static class StfsTestPackage
{
    public sealed record File(string Name, byte[] Data, string Folder = "", bool Chained = false);

    private const int Block = 0x1000;
    private const long FirstBlock = 0xB000;

    /// <summary>A file of <paramref name="length"/> bytes that differ from block to block.</summary>
    public static byte[] Bytes(int length, int seed)
    {
        var b = new byte[length];
        for (var i = 0; i < length; i++) b[i] = (byte)(seed + i * 7 + i / 256);
        return b;
    }

    public static byte[] Build(IReadOnlyList<File> files, uint contentType = 2, uint titleId = 0x4D5307D1, string displayName = "Pack 1",
        string titleName = "Test Game", int extraBlocks = 0)
    {
        // The entries: folders first, then files. A file table entry is 0x40 bytes, 64 to a block.
        var entries = new List<(string Name, bool Dir, File? File, int Parent)>();
        var folderIndex = new Dictionary<string, int>();
        foreach (var f in files.Where(f => f.Folder.Length > 0))
            if (!folderIndex.ContainsKey(f.Folder)) { folderIndex[f.Folder] = entries.Count; entries.Add((f.Folder, true, null, 0xFFFF)); }
        foreach (var f in files) entries.Add((f.Name, false, f, f.Folder.Length > 0 ? folderIndex[f.Folder] : 0xFFFF));

        var tableBlocks = (entries.Count + 63) / 64;
        var blocks = new List<byte[]>();
        for (var i = 0; i < tableBlocks; i++) blocks.Add(new byte[Block]);
        var next = new Dictionary<int, int>();           // chain pointers for files whose blocks are not in a row

        var start = new Dictionary<File, int>();
        var count = new Dictionary<File, int>();
        File[] chained = [.. files.Where(f => f.Chained)];
        foreach (var f in files.Where(f => !f.Chained))
        {
            start[f] = blocks.Count;
            count[f] = Math.Max(1, (f.Data.Length + Block - 1) / Block);
            for (var i = 0; i < count[f]; i++) blocks.Add(Slice(f.Data, i));
        }
        // Chained files take turns, block by block, so each one's blocks are scattered.
        var rounds = chained.Length == 0 ? 0 : chained.Max(f => Math.Max(1, (f.Data.Length + Block - 1) / Block));
        var last = new Dictionary<File, int>();
        for (var round = 0; round < rounds; round++)
            foreach (var f in chained)
            {
                var needed = Math.Max(1, (f.Data.Length + Block - 1) / Block);
                if (round >= needed) continue;
                var index = blocks.Count;
                blocks.Add(Slice(f.Data, round));
                if (round == 0) start[f] = index; else next[last[f]] = index;
                last[f] = index;
                count[f] = needed;
            }
        for (var i = 0; i < extraBlocks; i++) blocks.Add(Slice(Bytes(Block, 200 + i), 0));

        for (var e = 0; e < entries.Count; e++)
        {
            var (name, dir, file, parent) = entries[e];
            var span = blocks[e / 64].AsSpan((e % 64) * 0x40, 0x40);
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
        var total = blocks.Count;
        var groups = (total + 169) / 170;
        var physical = new List<byte[]?>();
        var level0 = new byte[groups][];
        for (var g = 0; g < groups; g++)
        {
            var table = new byte[Block];
            for (var i = 0; i < 170 && g * 170 + i < total; i++)
            {
                var n = g * 170 + i;
                SHA1.HashData(blocks[n]).CopyTo(table, i * 0x18);
                table[i * 0x18 + 0x14] = 0x80;
                var nx = next.TryGetValue(n, out var v) ? v : 0xFFFFFF;
                table[i * 0x18 + 0x15] = (byte)(nx >> 16); table[i * 0x18 + 0x16] = (byte)(nx >> 8); table[i * 0x18 + 0x17] = (byte)nx;
            }
            level0[g] = table;
        }
        var level1 = new byte[Block];
        for (var g = 0; g < groups; g++) SHA1.HashData(level0[g]).CopyTo(level1, g * 0x18);
        for (var g = 0; g < groups; g++)
        {
            physical.Add(level0[g]);
            for (var i = 0; i < 170 && g * 170 + i < total; i++) physical.Add(blocks[g * 170 + i]);
            if (g == 0 && groups > 1) physical.Add(level1);
        }

        var header = new byte[FirstBlock];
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
        SHA1.HashData(header.AsSpan(0x344)).CopyTo(header, 0x32C);

        using var output = new MemoryStream();
        output.Write(header);
        foreach (var p in physical) output.Write(p!);
        return output.ToArray();
    }

    /// <summary>Recomputes the header's own checksum after a test changed something in it.</summary>
    public static void FixHeaderHash(byte[] package) => SHA1.HashData(package.AsSpan(0x344, (int)FirstBlock - 0x344)).CopyTo(package, 0x32C);

    private static byte[] Slice(byte[] data, int index)
    {
        var block = new byte[Block];
        var from = index * Block;
        if (from < data.Length) Array.Copy(data, from, block, 0, Math.Min(Block, data.Length - from));
        return block;
    }

    private static void Be32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Le24(Span<byte> b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); }
}
