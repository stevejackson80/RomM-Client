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
        string cleaned = new string((name ?? "").Where(c => char.IsAsciiLetterOrDigit(c) || c == ' ').ToArray()).Trim();
        cleaned = DropLeading(cleaned, c => !char.IsAsciiLetter(c));
        if (cleaned.Length > 15) cleaned = cleaned[..15].TrimEnd();
        return cleaned.Length == 0 ? FallbackName : cleaned;
    }

    private static string DropLeading(string s, Func<char, bool> drop)
    {
        int i = 0;
        while (i < s.Length && drop(s[i])) i++;
        return s[i..];
    }

    /// <summary>The first profile already present under Xenia's content folder (made here, by Xenia, or by Xenia Manager), or null.</summary>
    public static string? FindExisting(string contentRoot)
    {
        if (!Directory.Exists(contentRoot)) return null;
        foreach (string? xuidDir in Directory.EnumerateDirectories(contentRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            string xuid = Path.GetFileName(xuidDir);
            if (xuid.Length == 16 && xuid.All(Uri.IsHexDigit) && File.Exists(AccountPath(contentRoot, xuid))) return xuid.ToUpperInvariant();
        }
        return null;
    }

    public static string AccountPath(string contentRoot, string xuid) =>
        Path.Combine(contentRoot, xuid, "FFFE07D1", "00010000", xuid, "Account");

    public const string FallbackName = "Player";
    private const string OwnerNoteFile = ".romm-gamertag";

    /// <summary>
    /// Uses the profile that exists, or creates one. Returns its XUID (16 hex digits). A profile this app made is renamed
    /// when the name it should have changes; one the player renamed or made themselves is left alone.
    /// </summary>
    public static string EnsureProfile(string contentRoot, string gamertag)
    {
        string name = SanitizeGamertag(gamertag);
        if (FindExisting(contentRoot) is { } existing)
        {
            RenameIfOurs(contentRoot, existing, name);
            return existing;
        }

        Span<byte> random = stackalloc byte[4];
        RandomNumberGenerator.Fill(random);
        string xuid = (OfflinePrefix | (BinaryPrimitives.ReadUInt32LittleEndian(random) & 0x7FFFFFFFu)).ToString("X16");

        string path = AccountPath(contentRoot, xuid);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, BuildAccountFile(name));
        File.WriteAllText(Path.Combine(contentRoot, xuid, OwnerNoteFile), name);
        return xuid;
    }

    private static void RenameIfOurs(string contentRoot, string xuid, string wanted)
    {
        if (wanted == FallbackName) return; // no real name known (offline): keep whatever is there
        string account = AccountPath(contentRoot, xuid);
        string note = Path.Combine(contentRoot, xuid, OwnerNoteFile);
        byte[] file = File.ReadAllBytes(account);
        string? current = ReadGamertag(file);
        if (current is null || current == wanted) return;

        // "Ours" = the name we last wrote (noted beside the profile), or the "Player" placeholder from an earlier version.
        bool ours = File.Exists(note) ? File.ReadAllText(note).Trim() == current : current == FallbackName;
        if (!ours) return;

        File.WriteAllBytes(account, WithGamertag(file, wanted));
        File.WriteAllText(note, wanted);
    }

    /// <summary>The same account file with only the gamertag changed (everything else in it is kept).</summary>
    public static byte[] WithGamertag(byte[] file, string gamertag)
    {
        byte[] hmac = file.AsSpan(0, HmacLength).ToArray();
        byte[] payload = Rc4(Hmac(hmac), file.AsSpan(HmacLength, ConfounderLength + AccountDataLength).ToArray());
        byte[] name = new byte[32];
        Encoding.BigEndianUnicode.GetBytes(SanitizeGamertag(gamertag), name);
        name.CopyTo(payload, ConfounderLength + 0x08);

        byte[] newHmac = Hmac(payload);
        byte[] result = new byte[file.Length];
        newHmac.CopyTo(result, 0);
        Rc4(Hmac(newHmac), payload).CopyTo(result, HmacLength);
        return result;
    }

    /// <summary>The encrypted account file for an offline profile (online XUID 0, no passcode, Live off).</summary>
    public static byte[] BuildAccountFile(string gamertag)
    {
        byte[] data = new byte[AccountDataLength];
        string name = SanitizeGamertag(gamertag);
        Encoding.BigEndianUnicode.GetBytes(name, data.AsSpan(0x08, 32)); // 0x00-0x07 flags stay 0, 0x28 online XUID stays 0

        byte[] payload = new byte[ConfounderLength + AccountDataLength];
        RandomNumberGenerator.Fill(payload.AsSpan(0, ConfounderLength));
        data.CopyTo(payload, ConfounderLength);

        byte[] hmac = Hmac(payload);                 // integrity hash over confounder + data
        byte[] rc4Key = Hmac(hmac);                  // the cipher key is derived from that hash
        byte[] encrypted = Rc4(rc4Key, payload);

        byte[] file = new byte[HmacLength + payload.Length];
        hmac.CopyTo(file, 0);
        encrypted.CopyTo(file, HmacLength);
        return file;
    }

    /// <summary>Reads the gamertag back out of an account file; null if the file is invalid.</summary>
    public static string? ReadGamertag(byte[] file)
    {
        if (file.Length < HmacLength + ConfounderLength + AccountDataLength) return null;
        byte[] hmac = file.AsSpan(0, HmacLength).ToArray();
        byte[] payload = Rc4(Hmac(hmac), file.AsSpan(HmacLength, ConfounderLength + AccountDataLength).ToArray());
        if (!Hmac(payload).AsSpan().SequenceEqual(hmac)) return null;
        return Encoding.BigEndianUnicode.GetString(payload, ConfounderLength + 0x08, 32).TrimEnd('\0');
    }

    private static byte[] Hmac(byte[] data)
    {
        using (HMACSHA1 h = new(RetailKey))
        {
            return h.ComputeHash(data).AsSpan(0, HmacLength).ToArray();
        }
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] s = new byte[256];
        for (int i = 0; i < 256; i++) s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }
        byte[] output = new byte[data.Length];
        int a = 0, b = 0;
        for (int k = 0; k < data.Length; k++)
        {
            a = (a + 1) & 0xFF;
            b = (b + s[a]) & 0xFF;
            (s[a], s[b]) = (s[b], s[a]);
            output[k] = (byte)(data[k] ^ s[(s[a] + s[b]) & 0xFF]);
        }
        return output;
    }
}
