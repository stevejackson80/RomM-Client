using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// The console's key material, read from the player's own <c>aes_keys.txt</c> (and <c>seeddb.bin</c> for games that
/// use seed encryption). Nothing is built in: no keys, no decryption.
/// </summary>
public sealed class N3dsKeys
{
    public required UInt128 Generator { get; init; }
    public required IReadOnlyDictionary<int, UInt128> KeyX { get; init; }
    public IReadOnlyDictionary<ulong, byte[]> Seeds { get; init; } = new Dictionary<ulong, byte[]>();

    /// <summary>
    /// Reads keys in either layout seen in the wild: Azahar's own (<c>:AES</c> header, <c>generatorConstant</c>) or the older one
    /// (<c>generator</c>, sometimes with "Retail 3DS" and "Dev 3DS" sections). Developer-console sections are ignored.
    /// </summary>
    public static N3dsKeys Load(string aesKeysFile, string? seedDbFile = null)
    {
        UInt128? generator = null;
        Dictionary<int, UInt128> keyX = new();
        string section = "";
        foreach (string raw in File.ReadLines(aesKeysFile))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) { section = line.TrimStart(':').Trim(); continue; }   // a section heading
            if (section.StartsWith("dev", StringComparison.OrdinalIgnoreCase)) continue;

            string name = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();
            if (value.Length < 32 || !value[..32].All(Uri.IsHexDigit)) continue;
            UInt128 key = BinaryPrimitives.ReadUInt128BigEndian(Convert.FromHexString(value[..32]));

            if (name is "generator" or "generatorConstant") generator ??= key;
            else if (name.StartsWith("slot0x", StringComparison.OrdinalIgnoreCase) && name.EndsWith("KeyX", StringComparison.OrdinalIgnoreCase)
                     && int.TryParse(name.AsSpan(6, name.Length - 10), System.Globalization.NumberStyles.HexNumber, null, out int slot))
                keyX.TryAdd(slot, key);
        }
        if (generator is null) throw new InvalidDataException("The keys file has no generator constant.");

        Dictionary<ulong, byte[]> seeds = new();
        if (seedDbFile is not null && File.Exists(seedDbFile))
        {
            byte[] db = File.ReadAllBytes(seedDbFile);
            uint count = db.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(db) : 0;
            for (int i = 0; i < count && 16 + (i + 1) * 32L <= db.Length; i++)
            {
                int entry = 16 + i * 32;
                seeds[BinaryPrimitives.ReadUInt64LittleEndian(db.AsSpan(entry))] = db.AsSpan(entry + 8, 16).ToArray();
            }
        }
        return new N3dsKeys { Generator = generator.Value, KeyX = keyX, Seeds = seeds };
    }

    /// <summary>The hardware key generator: normal = ((KeyX rotl 2) xor KeyY + constant) rotl 87, all as 128-bit values.</summary>
    public byte[] NormalKey(int slot, UInt128 keyY)
    {
        if (!KeyX.TryGetValue(slot, out UInt128 x)) throw new InvalidDataException($"The keys file has no key for slot 0x{slot:X2}.");
        UInt128 normal = UInt128.RotateLeft((UInt128.RotateLeft(x, 2) ^ keyY) + Generator, 87);
        byte[] bytes = new byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, normal);
        return bytes;
    }
}

/// <summary>
/// Turns a retail 3DS game file into a decrypted one in place. Azahar cannot run encrypted games, so this uses the
/// player's own console keys on the player's own copy, which is the same step the usual dumping tools perform.
/// Everything is checked against the hashes inside the file, so wrong keys fail cleanly instead of producing garbage.
/// </summary>
public static class N3dsDecryptor
{
    private const int Block = 0x200;
    private const int Chunk = 1 << 20;

    public enum Outcome { AlreadyReady, FlagFixed, Decrypted }

    /// <summary>
    /// Makes a 3DS game file something Azahar will open. Azahar refuses any game whose header says "encrypted", but many dumps
    /// are already decrypted with that header flag simply left unset: for those only the flag is fixed (no keys, no rewrite).
    /// A game that really is encrypted is decrypted with the player's keys, which are only asked for when needed.
    /// </summary>
    public static Outcome Prepare(string path, Func<N3dsKeys> keys, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        bool bare = Path.GetExtension(path).Equals(".cxi", StringComparison.OrdinalIgnoreCase);
        bool needsDecrypting = false;
        bool changed = false;
        using (FileStream fs = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            int index = 0;
            foreach (long start in PartitionStarts(fs, bare))
            {
                byte[] h = new byte[0x200];
                fs.Position = start;
                if (fs.Read(h, 0, h.Length) == h.Length && Magic(h, 0x100, "NCCH") && (h[0x188 + 7] & 0x04) == 0)
                {
                    if (LooksPlain(fs, start, h)) { MarkDecrypted(fs, start, h); changed = true; }
                    else if (index == 0) needsDecrypting = true;   // the game itself; the manual and update partitions don't matter
                }
                index++;
            }
        }
        if (!needsDecrypting) return changed ? Outcome.FlagFixed : Outcome.AlreadyReady;

        Decrypt(path, keys(), progress, ct);
        return Outcome.Decrypted;
    }

    /// <summary>True when the partition's extended header already matches the hash stored in the header, i.e. it isn't encrypted.</summary>
    private static bool LooksPlain(FileStream fs, long start, byte[] header)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x180)) < 0x400) return false;   // nothing to check it against
        byte[] exHeader = new byte[0x400];
        fs.Position = start + 0x200;
        fs.ReadExactly(exHeader);
        return SHA256.HashData(exHeader).AsSpan().SequenceEqual(header.AsSpan(0x160, 0x20));
    }

    private static void MarkDecrypted(FileStream fs, long start, byte[] header)
    {
        Span<byte> flags = header.AsSpan(0x188, 8);
        flags[3] = 0;
        flags[7] = (byte)((flags[7] & ~0x21) | 0x04);
        fs.Position = start + 0x188;
        fs.Write(flags);
        fs.Flush();
    }

    private static IEnumerable<long> PartitionStarts(FileStream fs, bool bareNcch)
    {
        byte[] head = new byte[0x200];
        fs.Position = 0;
        fs.ReadExactly(head);
        if (!bareNcch && Magic(head, 0x100, "NCSD"))
        {
            int unit = Block << head[0x188 + 6];
            for (int i = 0; i < 8; i++)
                if (BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x124 + i * 8)) > 0)
                    yield return BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x120 + i * 8)) * (long)unit;
        }
        else if (Magic(head, 0x100, "NCCH")) yield return 0;
    }

    /// <summary>Decrypts the file. The original is only replaced once the whole copy has been decrypted and checked.</summary>
    public static void Decrypt(string path, N3dsKeys keys, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        string temp = path + ".decrypting";
        File.Copy(path, temp, overwrite: true);
        try
        {
            using (FileStream fs = new(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                    DecryptStream(fs, Path.GetExtension(path).Equals(".cxi", StringComparison.OrdinalIgnoreCase), keys, progress, ct);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } }
    }

    internal static void DecryptStream(FileStream fs, bool bareNcch, N3dsKeys keys, IProgress<double>? progress, CancellationToken ct)
    {
        List<(long start, long length)> partitions = new();
        byte[] head = new byte[0x200];
        fs.Position = 0;
        fs.ReadExactly(head);
        if (!bareNcch && Magic(head, 0x100, "NCSD"))
        {
            int unit = Block << head[0x188 + 6];
            for (int i = 0; i < 8; i++)
            {
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x120 + i * 8));
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(0x124 + i * 8));
                if (size > 0) partitions.Add((offset * (long)unit, size * (long)unit));
            }
        }
        else if (Magic(head, 0x100, "NCCH")) partitions.Add((0, fs.Length));
        else throw new InvalidDataException("This isn't a 3DS game file.");

        long total = partitions.Sum(p => p.length), done = 0;
        foreach ((long start, long length) in partitions)
        {
            ct.ThrowIfCancellationRequested();
            DecryptNcch(fs, start, keys, c => progress?.Report((double)(done + c) / Math.Max(1, total)), ct);
            done += length;
        }
    }

    private static bool Magic(byte[] data, int offset, string text) => text.Select((c, i) => data[offset + i] == (byte)c).All(x => x);

    private static void DecryptNcch(FileStream fs, long start, N3dsKeys keys, Action<long> progress, CancellationToken ct)
    {
        byte[] h = new byte[0x200];
        fs.Position = start;
        if (fs.Read(h, 0, h.Length) != h.Length || !Magic(h, 0x100, "NCCH")) return;   // not a game partition: leave it be

        Span<byte> flags = h.AsSpan(0x188, 8);
        if ((flags[7] & 0x04) != 0) return;                                          // already decrypted
        if ((flags[7] & 0x01) != 0) throw new NotSupportedException("This game uses a fixed key, which isn't supported.");
        if (BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(0x112)) == 1) throw new NotSupportedException("This game file uses an old encryption layout that isn't supported.");

        int unit = Block << flags[6];
        UInt128 keyY = BinaryPrimitives.ReadUInt128BigEndian(h.AsSpan(0, 16));            // the first 16 bytes of the file's signature
        byte[] primary = keys.NormalKey(0x2C, keyY);

        UInt128 keyY2 = keyY;
        if ((flags[7] & 0x20) != 0)
        {
            ulong titleId = BinaryPrimitives.ReadUInt64LittleEndian(h.AsSpan(0x118));
            if (!keys.Seeds.TryGetValue(titleId, out byte[]? seed))
                throw new InvalidDataException("This game needs a seed that isn't in seeddb.bin.");
            byte[] material = new byte[32];
            h.AsSpan(0, 16).CopyTo(material);
            seed.CopyTo(material, 16);
            keyY2 = BinaryPrimitives.ReadUInt128BigEndian(SHA256.HashData(material).AsSpan(0, 16));
        }
        byte method = flags[3];
        int secondarySlot = method switch { 0 => 0x2C, 1 => 0x25, 0x0A => 0x18, 0x0B => 0x1B, _ => throw new NotSupportedException($"Unknown encryption method {method}.") };
        byte[] secondary = secondarySlot == 0x2C && (flags[7] & 0x20) == 0 ? primary : keys.NormalKey(secondarySlot, keyY2);

        byte[] partitionId = new byte[8];
        h.AsSpan(0x108, 8).CopyTo(partitionId);
        Array.Reverse(partitionId);                                                    // counters use it big-endian

        // 1. Extended header (0x800 bytes: the header proper and the access descriptor). Check it before touching anything else.
        uint exHeaderSize = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(0x180));
        if (exHeaderSize > 0)
        {
            byte[] probe = new byte[0x400];
            fs.Position = start + 0x200;
            fs.ReadExactly(probe);
            Crypt(probe, 0, probe.Length, primary, Counter(partitionId, 1), 0);
            if (!SHA256.HashData(probe).AsSpan().SequenceEqual(h.AsSpan(0x160, 0x20)))
                throw new InvalidDataException("These keys do not decrypt this game (its extended header does not check out).");
            CryptRegion(fs, start + 0x200, 0x800, primary, Counter(partitionId, 1), 0, ct, _ => { });
        }

        // 2. ExeFS: header and the icon/banner under the original key; everything else under the secondary key.
        long exeOffset = start + BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(0x1A0)) * (long)unit;
        long exeSize = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(0x1A4)) * (long)unit;
        if (exeSize > 0)
        {
            CryptRegion(fs, exeOffset, Block, primary, Counter(partitionId, 2), 0, ct, _ => { });
            byte[] exeHeader = new byte[Block];
            fs.Position = exeOffset;
            fs.ReadExactly(exeHeader);
            for (int i = 0; i < 10; i++)
            {
                Span<byte> entry = exeHeader.AsSpan(i * 16, 16);
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
                if (entry[0] == 0 || size == 0) continue;
                string name = Encoding.ASCII.GetString(entry[..8]).TrimEnd('\0');
                long offsetInExe = Block + (long)BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
                uint rounded = (size + Block - 1) / Block * Block;
                byte[] key = name is "icon" or "banner" ? primary : secondary;
                CryptRegion(fs, exeOffset + offsetInExe, rounded, key, Counter(partitionId, 2), offsetInExe, ct, _ => { });
            }
        }

        // 3. RomFS under the secondary key.
        long romOffset = start + BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(0x1B0)) * (long)unit;
        long romSize = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(0x1B4)) * (long)unit;
        if (romSize > 0)
            CryptRegion(fs, romOffset, romSize, secondary, Counter(partitionId, 3), 0, ct, progress);

        // 4. Last, mark the partition as decrypted (only reached once every region above went through).
        flags[3] = 0;
        flags[7] = (byte)((flags[7] & ~0x21) | 0x04);
        fs.Position = start + 0x188;
        fs.Write(flags);
        fs.Flush();
    }

    /// <summary>The starting counter for one region: the partition id, the region type, zeros.</summary>
    private static byte[] Counter(byte[] partitionId, byte type)
    {
        byte[] ctr = new byte[16];
        partitionId.CopyTo(ctr, 0);
        ctr[8] = type;
        return ctr;
    }

    private static void CryptRegion(FileStream fs, long position, long length, byte[] key, byte[] counter, long counterOffset,
        CancellationToken ct, Action<long> progress)
    {
        byte[] buffer = new byte[Chunk];
        long done = 0;
        while (done < length)
        {
            ct.ThrowIfCancellationRequested();
            int n = (int)Math.Min(Chunk, length - done);
            fs.Position = position + done;
            fs.ReadExactly(buffer, 0, n);
            Crypt(buffer, 0, n, key, counter, counterOffset + done);
            fs.Position = position + done;
            fs.Write(buffer, 0, n);
            done += n;
            progress(done);
        }
    }

    /// <summary>AES-128 in counter mode (the same operation encrypts and decrypts).</summary>
    internal static void Crypt(byte[] data, int offset, int length, byte[] key, byte[] counter, long counterOffset)
    {
        using (Aes aes = Aes.Create())
        {
            aes.Key = key;
            int blocks = (length + 15) / 16;
            byte[] counters = new byte[blocks * 16];
            UInt128 baseValue = BinaryPrimitives.ReadUInt128BigEndian(counter) + (UInt128)(counterOffset / 16);
            for (int i = 0; i < blocks; i++)
                BinaryPrimitives.WriteUInt128BigEndian(counters.AsSpan(i * 16), baseValue + (UInt128)i);
            byte[] stream = aes.EncryptEcb(counters, PaddingMode.None);
            for (int i = 0; i < length; i++) data[offset + i] ^= stream[i];
        }
    }

    /// <summary>For tests: the same transform as <see cref="Decrypt"/> applied the other way round is not needed, as CTR is symmetric.</summary>
    internal static byte[] EncryptForTest(byte[] data, byte[] key, byte[] counter, long counterOffset)
    {
        byte[] copy = (byte[])data.Clone();
        Crypt(copy, 0, copy.Length, key, counter, counterOffset);
        return copy;
    }
}
