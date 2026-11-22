using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Storage;

/// <summary>
/// Keeps the saved password or API token unreadable at rest.
/// Windows uses DPAPI (tied to the signed-in user). Elsewhere there is no OS-wide equivalent that works without a desktop
/// keyring service, so the secret is encrypted with a random key kept in the user's config folder with owner-only
/// permissions: that stops casual disclosure (a copied or backed-up data folder), not other programs running as the same user.
/// </summary>
public static class SecretProtector
{
    private const string Prefix = "k1:";

    /// <summary>Where the key lives on non-Windows systems.</summary>
    public static string KeyFile { get; set; } = DefaultKeyFile();

    private static string DefaultKeyFile()
    {
        string? config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(config, "romm-frontend", "secret.key");
    }

    public static string Protect(string secret) =>
        OperatingSystem.IsWindows()
            ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser))
            : EncryptWithKeyFile(secret, KeyFile);

    /// <summary>The secret, or null if it can't be read (another user or machine, a lost key, a damaged value).</summary>
    public static string? Unprotect(string protectedValue)
    {
        try
        {
            if (protectedValue.StartsWith(Prefix, StringComparison.Ordinal)) return DecryptWithKeyFile(protectedValue, KeyFile);
            if (!OperatingSystem.IsWindows()) return null;   // a Windows (DPAPI) value can't be read here
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string EncryptWithKeyFile(string secret, string keyFile)
    {
        byte[] plain = Encoding.UTF8.GetBytes(secret);
        byte[] nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        byte[] tag = new byte[AesGcm.TagByteSizes.MaxSize];
        byte[] cipher = new byte[plain.Length];
        using (AesGcm aes = new(LoadOrCreateKey(keyFile), tag.Length))
        {
            aes.Encrypt(nonce, plain, cipher, tag);
        }
        return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    internal static string? DecryptWithKeyFile(string protectedValue, string keyFile)
    {
        byte[] data = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        int nonceLen = AesGcm.NonceByteSizes.MaxSize, tagLen = AesGcm.TagByteSizes.MaxSize;
        if (data.Length < nonceLen + tagLen || !File.Exists(keyFile)) return null;
        byte[] plain = new byte[data.Length - nonceLen - tagLen];
        using (AesGcm aes = new(File.ReadAllBytes(keyFile), tagLen))
        {
            aes.Decrypt(data.AsSpan(0, nonceLen), data.AsSpan(nonceLen + tagLen), data.AsSpan(nonceLen, tagLen), plain);
            return Encoding.UTF8.GetString(plain);
        }
    }

    private static byte[] LoadOrCreateKey(string keyFile)
    {
        if (File.Exists(keyFile)) return File.ReadAllBytes(keyFile);

        Directory.CreateDirectory(Path.GetDirectoryName(keyFile)!);
        byte[] key = RandomNumberGenerator.GetBytes(32);
        // Create the file readable by its owner only before any key bytes are written to it.
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (FileStream f = new(keyFile, options))
        {
            f.Write(key);
        }
        return key;
    }
}
