using System.Buffers.Binary;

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
