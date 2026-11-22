using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>One file or folder inside an Xbox 360 package.</summary>
/// <param name="Name">Its name (no folders in it).</param>
/// <param name="IsDirectory">A folder.</param>
/// <param name="Contiguous">Its blocks follow one another (otherwise they are found by following the hash table's chain).</param>
/// <param name="AllocatedBlocks">How many 4 KB blocks it takes.</param>
/// <param name="StartBlock">Its first block.</param>
/// <param name="ParentIndex">The entry of the folder it is in (0xFFFF for the top).</param>
/// <param name="Length">Its size in bytes.</param>
public sealed record StfsEntry(string Name, bool IsDirectory, bool Contiguous, int AllocatedBlocks, int StartBlock, int ParentIndex, long Length);

/// <summary>What the first bytes of a package say about it (enough to decide where it belongs without reading the rest).</summary>
/// <param name="Magic">"CON ", "LIVE" or "PIRS".</param>
/// <param name="ContentType">What kind of content it is (2 is downloadable content).</param>
/// <param name="TitleId">The game it is for.</param>
/// <param name="DisplayName">Its name, such as "Pack 1".</param>
/// <param name="TitleName">The name of the game it is for, such as "Project Gotham Racing 3" (may be empty).</param>
/// <param name="HeaderSize">The "header size" field; the first data block starts after it, rounded up to 4 KB.</param>
public sealed record StfsHeaderInfo(string Magic, uint ContentType, uint TitleId, string DisplayName, string TitleName, uint HeaderSize)
{
    public long FirstBlockOffset => (HeaderSize + 0xFFFL) & ~0xFFFL;
}

/// <summary>
/// An Xbox 360 content package (STFS: the "CON ", "LIVE" and "PIRS" files that downloadable content comes in). It can check that a package
/// is whole and unchanged (its header, its size, and every block against the hash tables that lead up to the hash in the header), and
/// unpack the files inside it. The layout follows the Free60 documentation and was checked against the reader in the Xenia project and
/// against real packages; only read-only packages (all downloadable content) are supported.
/// </summary>
public sealed class StfsPackage
{
    public const int BlockSize = 0x1000;
    private const int HashesPerTable = 170;          // 0xAA entries in one hash table
    private const int Level1Span = 28900;            // data blocks one level-1 table covers (170 x 170)
    private const int Level2Span = 4913000;          // 170 x 170 x 170
    private const int HashEntrySize = 0x18;          // a 20-byte SHA-1, a status byte and the next block
    private const int EndOfChain = 0xFFFFFF;
    private const int MinimumHeader = 0x400;

    /// <summary>How many bytes from the start of a file <see cref="ReadHeader"/> needs.</summary>
    public const int StartLength = 0x1800;

    private static readonly int[] Spans = [HashesPerTable, Level1Span, Level2Span];

    private readonly Stream _stream;
    private readonly byte[] _header;
    private readonly int _tableBlocks;   // blocks one hash table takes: 1 for a read-only package, 2 otherwise
    private readonly long _step0;
    private readonly long _step1;

    public StfsHeaderInfo Info { get; }
    public bool ReadOnly { get; }
    public long Length { get; }
    public int TotalBlocks { get; }
    public int FreeBlocks { get; }
    public int FileTableBlockCount { get; }
    public int FileTableBlockNumber { get; }
    public byte[] TopHash { get; }
    public byte[] HeaderHash { get; }
    public uint VolumeType { get; }

    private StfsPackage(Stream stream, byte[] header, StfsHeaderInfo info)
    {
        _stream = stream;
        _header = header;
        Info = info;
        Length = stream.Length;
        byte flags = header[0x37B];
        ReadOnly = (flags & 1) != 0;
        _tableBlocks = ReadOnly ? 1 : 2;
        _step0 = HashesPerTable + _tableBlocks;
        _step1 = Level1Span + (HashesPerTable + 1L) * _tableBlocks;
        FileTableBlockCount = header[0x37C] | (header[0x37D] << 8);
        FileTableBlockNumber = header[0x37E] | (header[0x37F] << 8) | (header[0x380] << 16);
        TopHash = header.AsSpan(0x381, 20).ToArray();
        TotalBlocks = (int)ReadUInt32(header, 0x395);
        FreeBlocks = (int)ReadUInt32(header, 0x399);
        HeaderHash = header.AsSpan(0x32C, 20).ToArray();
        VolumeType = ReadUInt32(header, 0x3A9);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> b, int offset) =>
        ((uint)b[offset] << 24) | ((uint)b[offset + 1] << 16) | ((uint)b[offset + 2] << 8) | b[offset + 3];

    private static int ReadUInt24Le(ReadOnlySpan<byte> b, int offset) => b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16);

    private static int ReadUInt24Be(ReadOnlySpan<byte> b, int offset) => (b[offset] << 16) | (b[offset + 1] << 8) | b[offset + 2];

    /// <summary>
    /// What the start of a file says if it is a package, or null if it is not one. Needs the first <see cref="StartLength"/> bytes
    /// (the whole header, 0xB000 bytes or so, is not needed for this).
    /// </summary>
    public static StfsHeaderInfo? ReadHeader(ReadOnlySpan<byte> start)
    {
        if (start.Length < StartLength) return null;
        string magic = Encoding.ASCII.GetString(start[..4]);
        if (magic is not ("CON " or "LIVE" or "PIRS")) return null;
        uint headerSize = ReadUInt32(start, 0x340);
        if (headerSize < MinimumHeader || headerSize > 0x100000) return null;
        // The display name is 0x80 bytes of UTF-16 (big-endian), the first of the languages; the title name is 0x80 more at 0x1691.
        return new StfsHeaderInfo(magic, ReadUInt32(start, 0x344), ReadUInt32(start, 0x360), Text(start.Slice(0x411, 0x80)), Text(start.Slice(0x1691, 0x80)), headerSize);
    }

    private static string Text(ReadOnlySpan<byte> utf16BigEndian)
    {
        string text = Encoding.BigEndianUnicode.GetString(utf16BigEndian);
        int end = text.IndexOf('\0');
        return (end >= 0 ? text[..end] : text).Trim();
    }

    /// <summary>Opens a package that is a seekable stream. Returns null (with the reason) when it is not a package that can be read.</summary>
    public static StfsPackage? Open(Stream stream, out string? problem)
    {
        problem = null;
        if (!stream.CanSeek) { problem = "can't be read here"; return null; }
        stream.Seek(0, SeekOrigin.Begin);
        byte[] start = new byte[StartLength];
        int read = ReadFully(stream, start);
        if (read < start.Length || ReadHeader(start) is not { } info) { problem = "isn't an Xbox 360 package"; return null; }
        long first = info.FirstBlockOffset;
        if (stream.Length < first + BlockSize) { problem = "is cut short: it ends before its first block"; return null; }
        byte[] header = new byte[first];
        stream.Seek(0, SeekOrigin.Begin);
        if (ReadFully(stream, header) < header.Length) { problem = "is cut short in its header"; return null; }
        return new StfsPackage(stream, header, info);
    }

    private static int ReadFully(Stream s, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = s.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    // ---------------------------------------------------------------- where things are

    /// <summary>The block (in the file, counting hash tables) that data block <paramref name="n"/> is in.</summary>
    public long DataPhysical(long n)
    {
        long result = n;
        for (int i = 0; i < Spans.Length; i++)
        {
            result += ((n + Spans[i]) / Spans[i]) * _tableBlocks;
            if (n < Spans[i]) break;
        }
        return result;
    }

    /// <summary>The block holding the hash table of the given level (0, 1 or 2) that covers data block <paramref name="n"/>.</summary>
    public long HashTablePhysical(int level, long n)
    {
        switch (level)
        {
            case 0:
                if (n < HashesPerTable) return 0;
                long num = (n / HashesPerTable) * _step0 + ((n / Level1Span) + 1) * _tableBlocks;
                return n >= Level1Span ? num + _tableBlocks : num;
            case 1:
                return n < Level1Span ? _step0 : (n / Level1Span) * _step1 + _tableBlocks;
            default:
                return _step1;
        }
    }

    private long OffsetOf(long physicalBlock) => Info.FirstBlockOffset + physicalBlock * BlockSize;

    /// <summary>How long the file must be for the blocks and hash tables the header says it has.</summary>
    public long ExpectedLength => TotalBlocks == 0 ? Info.FirstBlockOffset : OffsetOf(DataPhysical(TotalBlocks - 1) + 1);

    private byte[] ReadBlock(long physicalBlock)
    {
        long offset = OffsetOf(physicalBlock);
        if (offset + BlockSize > Length) throw new InvalidDataException("A block is beyond the end of the file.");
        byte[] block = new byte[BlockSize];
        _stream.Seek(offset, SeekOrigin.Begin);
        if (ReadFully(_stream, block) < BlockSize) throw new InvalidDataException("A block could not be read.");
        return block;
    }

    // ---------------------------------------------------------------- checking

    /// <summary>
    /// Checks the package and returns what is wrong with it (empty when it is whole). Looks at: the header's own checksum, the file size
    /// against the blocks the header counts, and every data block and hash table against the hashes above it, up to the hash in the header.
    /// Microsoft's signature is not checked (a package can only be signed by a key this program does not have).
    /// </summary>
    public IReadOnlyList<string> Verify(CancellationToken ct = default)
    {
        List<string> problems = new();
        if (!ReadOnly) { problems.Add("is not a read-only package, which this program can't check or unpack"); return problems; }
        if (VolumeType != 0) { problems.Add("is not an STFS package"); return problems; }
        if (_header[0x379] != 0x24) { problems.Add("has a damaged header (the volume descriptor is the wrong size)"); return problems; }

        byte[] computedHeader = SHA1.HashData(_header.AsSpan(0x344, _header.Length - 0x344));
        if (!computedHeader.AsSpan().SequenceEqual(HeaderHash)) problems.Add("has a damaged header: its checksum does not match");

        long expected = ExpectedLength;
        if (Length < expected) { problems.Add($"is cut short: it is {Length:N0} bytes and should be {expected:N0}"); return problems; }
        if (Length > expected && FreeBlocks == 0) problems.Add($"is {Length - expected:N0} bytes longer than it should be");

        try { VerifyHashes(problems, ct); }
        catch (InvalidDataException ex) { problems.Add("is damaged: " + ex.Message.TrimEnd('.').ToLowerInvariant()); }
        return problems;
    }

    private static bool Matches(byte[] block, byte[] table, int index) =>
        SHA1.HashData(block).AsSpan().SequenceEqual(table.AsSpan(index * HashEntrySize, 20));

    private void VerifyHashes(List<string> problems, CancellationToken ct)
    {
        int total = TotalBlocks;
        if (total == 0) return;
        int topLevel = total > Level1Span ? 2 : total > HashesPerTable ? 1 : 0;
        long topPhysical = topLevel == 2 ? _step1 : topLevel == 1 ? _step0 : 0;

        byte[] top = ReadBlock(topPhysical);
        if (!SHA1.HashData(top).AsSpan().SequenceEqual(TopHash))
            problems.Add("has a damaged hash table: the one at the top does not match the header");

        // Level 1 tables against the level 2 table.
        if (topLevel == 2)
        {
            int groups1 = (total + Level1Span - 1) / Level1Span;
            int bad = 0;
            for (int m = 0; m < groups1; m++)
            {
                ct.ThrowIfCancellationRequested();
                byte[] table = ReadBlock(HashTablePhysical(1, (long)m * Level1Span));
                if (!Matches(table, top, m)) bad++;
            }
            if (bad > 0) problems.Add($"has {bad} damaged hash table{(bad == 1 ? "" : "s")} (level 1)");
        }

        // Level 0 tables against their level 1 table.
        int groups0 = (total + HashesPerTable - 1) / HashesPerTable;
        byte[][] level0 = new byte[groups0][];
        int badTables = 0;
        for (int k = 0; k < groups0; k++)
        {
            ct.ThrowIfCancellationRequested();
            long n = (long)k * HashesPerTable;
            level0[k] = ReadBlock(HashTablePhysical(0, n));
            if (topLevel == 0) continue;
            byte[] parent = ReadBlock(HashTablePhysical(1, n));
            if (!Matches(level0[k], parent, k % HashesPerTable)) badTables++;
        }
        if (badTables > 0) problems.Add($"has {badTables} damaged hash table{(badTables == 1 ? "" : "s")}");

        // Every data block against its entry in its level 0 table.
        int badBlocks = 0;
        long firstBad = -1;
        for (int n = 0; n < total; n++)
        {
            if ((n & 0xFF) == 0) ct.ThrowIfCancellationRequested();
            byte[] block = ReadBlock(DataPhysical(n));
            if (!Matches(block, level0[n / HashesPerTable], n % HashesPerTable))
            {
                badBlocks++;
                if (firstBad < 0) firstBad = n;
            }
        }
        if (badBlocks > 0)
            problems.Add($"is damaged: {badBlocks:N0} of its {total:N0} blocks do not match their checksums (the first is block {firstBad:N0})");
    }

    // ---------------------------------------------------------------- the files inside

    private int NextBlock(int n)
    {
        byte[] table = ReadBlock(HashTablePhysical(0, n));
        return ReadUInt24Be(table.AsSpan((n % HashesPerTable) * HashEntrySize + 0x15, 3), 0);
    }

    /// <summary>The files and folders in the package, in the order its file table lists them.</summary>
    public IReadOnlyList<StfsEntry> ReadEntries()
    {
        List<StfsEntry> entries = new();
        int block = FileTableBlockNumber;
        for (int i = 0; i < FileTableBlockCount; i++)
        {
            if (block < 0 || block >= TotalBlocks) throw new InvalidDataException("The file table is outside the package.");
            byte[] data = ReadBlock(DataPhysical(block));
            for (int e = 0; e < BlockSize / 0x40; e++)
            {
                Span<byte> span = data.AsSpan(e * 0x40, 0x40);
                byte flags = span[0x28];
                int nameLength = flags & 0x3F;
                if (nameLength == 0) break;
                string name = Encoding.ASCII.GetString(span[..nameLength]);
                long length = ((long)span[0x34] << 24) | ((long)span[0x35] << 16) | ((long)span[0x36] << 8) | span[0x37];
                entries.Add(new StfsEntry(name, (flags & 0x80) != 0, (flags & 0x40) != 0, ReadUInt24Le(span, 0x2C), ReadUInt24Le(span, 0x2F),
                    (span[0x32] << 8) | span[0x33], length));
            }
            if (i + 1 < FileTableBlockCount)
            {
                block = NextBlock(block);
                if (block == EndOfChain) break;
            }
        }
        return entries;
    }

    /// <summary>
    /// Unpacks the files into <paramref name="folder"/>, as Xenia's Install Content does. The package should have passed
    /// <see cref="Verify"/> first. Throws <see cref="InvalidDataException"/> if the file table is not sound.
    /// </summary>
    public void ExtractTo(string folder, CancellationToken ct = default)
    {
        IReadOnlyList<StfsEntry> entries = ReadEntries();
        string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        string?[] paths = new string?[entries.Count];

        string PathOf(int index, int depth)
        {
            if (depth > 64) throw new InvalidDataException("The folders inside the package are nested too deep.");
            StfsEntry entry = entries[index];
            string parent = entry.ParentIndex == 0xFFFF ? folder : entry.ParentIndex < entries.Count && entry.ParentIndex != index
                ? (paths[entry.ParentIndex] ??= PathOf(entry.ParentIndex, depth + 1))
                : throw new InvalidDataException("A file in the package is in a folder that does not exist.");
            if (entry.Name is "." or ".." || entry.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException($"A file in the package has a name that can't be used ({entry.Name}).");
            string full = Path.GetFullPath(Path.Combine(parent, entry.Name));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A file in the package would be outside its folder.");
            return full;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            StfsEntry entry = entries[i];
            string path = paths[i] ??= PathOf(i, 0);
            if (entry.IsDirectory) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (FileStream output = File.Create(path))
            {
                WriteFile(entry, output, ct);
            }
        }
    }

    private void WriteFile(StfsEntry entry, Stream output, CancellationToken ct)
    {
        long remaining = entry.Length;
        if (remaining == 0) return;
        int needed = (int)((remaining + BlockSize - 1) / BlockSize);
        if (entry.AllocatedBlocks < needed) throw new InvalidDataException($"{entry.Name} has fewer blocks than its size needs.");
        int block = entry.StartBlock;
        for (int i = 0; i < needed; i++)
        {
            if ((i & 0xFF) == 0) ct.ThrowIfCancellationRequested();
            if (block < 0 || block >= TotalBlocks) throw new InvalidDataException($"{entry.Name} runs past the end of the package.");
            byte[] data = ReadBlock(DataPhysical(block));
            int take = (int)Math.Min(BlockSize, remaining);
            output.Write(data, 0, take);
            remaining -= take;
            if (i + 1 < needed) block = entry.Contiguous ? block + 1 : NextBlock(block);
            if (!entry.Contiguous && block == EndOfChain && i + 1 < needed) throw new InvalidDataException($"{entry.Name} ends before its size.");
        }
    }
}
