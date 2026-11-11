using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// An offline Xbox 360 gamer profile for Xenia, so games can save. Xenia keeps a profile as
/// <c>content/&lt;XUID&gt;/FFFE07D1/00010000/&lt;XUID&gt;/Account</c>, an encrypted 404-byte file (this is the layout Xenia
/// Manager writes too), and logs profiles in at start-up from <c>[Profiles] logged_profile_slot_0_xuid</c>.
/// </summary>
public static class XeniaProfile
{
    private const int ConfounderLength = 8;
    private const int HmacLength = 16;
    private const int AccountDataLength = 380;
    private const ulong OfflinePrefix = 0xE03UL << 52;

    // Xbox 360 retail account-file key, the same one Xenia itself uses to read and write these files.
    private static readonly byte[] RetailKey = [0xE1, 0xBC, 0x15, 0x9C, 0x73, 0xB1, 0xEA, 0xE9, 0xAB, 0x31, 0x70, 0xF3, 0xAD, 0x47, 0xEB, 0xF3];

    /// <summary>Gamertag rules: 1-15 characters, letters, digits and single spaces, starting with a letter.</summary>
    public static string SanitizeGamertag(string? name)
    {
        var cleaned = new string((name ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == ' ').ToArray()).Trim();
        cleaned = DropLeading(cleaned, c => !char.IsAsciiLetter(c));
        if (cleaned.Length > 15) cleaned = cleaned[..15].TrimEnd();
        return cleaned.Length == 0 ? "Player" : cleaned;
    }

    private static string DropLeading(string s, Func<char, bool> drop)
    {
        var i = 0;
        while (i < s.Length && drop(s[i])) i++;
        return s[i..];
    }

    /// <summary>The first profile already present under Xenia's content folder (made here, by Xenia, or by Xenia Manager), or null.</summary>
    public static string? FindExisting(string contentRoot)
    {
        if (!Directory.Exists(contentRoot)) return null;
        foreach (var xuidDir in Directory.EnumerateDirectories(contentRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var xuid = Path.GetFileName(xuidDir);
            if (xuid.Length == 16 && xuid.All(Uri.IsHexDigit) && File.Exists(AccountPath(contentRoot, xuid))) return xuid.ToUpperInvariant();
        }
        return null;
    }

    public static string AccountPath(string contentRoot, string xuid) =>
        Path.Combine(contentRoot, xuid, "FFFE07D1", "00010000", xuid, "Account");

    /// <summary>Uses the profile that exists, or creates one. Returns its XUID (16 hex digits).</summary>
    public static string EnsureProfile(string contentRoot, string gamertag)
    {
        if (FindExisting(contentRoot) is { } existing) return existing;

        Span<byte> random = stackalloc byte[4];
        RandomNumberGenerator.Fill(random);
        var xuid = (OfflinePrefix | (BinaryPrimitives.ReadUInt32LittleEndian(random) & 0x7FFFFFFFu)).ToString("X16");

        var path = AccountPath(contentRoot, xuid);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, BuildAccountFile(gamertag));
        return xuid;
    }

    /// <summary>The encrypted account file for an offline profile (online XUID 0, no passcode, Live off).</summary>
    public static byte[] BuildAccountFile(string gamertag)
    {
        var data = new byte[AccountDataLength];
        var name = SanitizeGamertag(gamertag);
        Encoding.BigEndianUnicode.GetBytes(name, data.AsSpan(0x08, 32)); // 0x00-0x07 flags stay 0, 0x28 online XUID stays 0

        var payload = new byte[ConfounderLength + AccountDataLength];
        RandomNumberGenerator.Fill(payload.AsSpan(0, ConfounderLength));
        data.CopyTo(payload, ConfounderLength);

        var hmac = Hmac(payload);                 // integrity hash over confounder + data
        var rc4Key = Hmac(hmac);                  // the cipher key is derived from that hash
        var encrypted = Rc4(rc4Key, payload);

        var file = new byte[HmacLength + payload.Length];
        hmac.CopyTo(file, 0);
        encrypted.CopyTo(file, HmacLength);
        return file;
    }

    /// <summary>Reads the gamertag back out of an account file; null if the file is invalid.</summary>
    public static string? ReadGamertag(byte[] file)
    {
        if (file.Length < HmacLength + ConfounderLength + AccountDataLength) return null;
        var hmac = file.AsSpan(0, HmacLength).ToArray();
        var payload = Rc4(Hmac(hmac), file.AsSpan(HmacLength, ConfounderLength + AccountDataLength).ToArray());
        if (!Hmac(payload).AsSpan().SequenceEqual(hmac)) return null;
        return Encoding.BigEndianUnicode.GetString(payload, ConfounderLength + 0x08, 32).TrimEnd('\0');
    }

    private static byte[] Hmac(byte[] data)
    {
        using var h = new HMACSHA1(RetailKey);
        return h.ComputeHash(data).AsSpan(0, HmacLength).ToArray();
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        var s = new byte[256];
        for (var i = 0; i < 256; i++) s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }
        var output = new byte[data.Length];
        int a = 0, b = 0;
        for (var k = 0; k < data.Length; k++)
        {
            a = (a + 1) & 0xFF;
            b = (b + s[a]) & 0xFF;
            (s[a], s[b]) = (s[b], s[a]);
            output[k] = (byte)(data[k] ^ s[(s[a] + s[b]) & 0xFF]);
        }
        return output;
    }
}
