namespace RommFrontend.Core.Emulators;

/// <summary>The files Azahar reads the console's keys from, which come from the 3DS platform's firmware on the RomM server.</summary>
public static class AzaharKeys
{
    private static readonly string[] KeyFiles = ["aes_keys.txt", "seeddb.bin", "boot9.bin", "secret_sector.bin"];

    /// <summary>Copies any key files among the platform's firmware into Azahar's <c>sysdata</c> folder.</summary>
    public static void Install(IEnumerable<string> firmware, string sysdataDir)
    {
        foreach (string f in firmware)
        {
            string name = Path.GetFileName(f);
            string? match = KeyFiles.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            Directory.CreateDirectory(sysdataDir);
            string dest = Path.Combine(sysdataDir, match);
            if (!File.Exists(dest) || new FileInfo(dest).Length != new FileInfo(f).Length) File.Copy(f, dest, overwrite: true);
        }
    }

    public static bool HasKeys(string sysdataDir) =>
        File.Exists(Path.Combine(sysdataDir, "aes_keys.txt")) || File.Exists(Path.Combine(sysdataDir, "boot9.bin"));

    public const string MissingKeysMessage =
        "This 3DS game is encrypted and Azahar can't run encrypted games. To decrypt it here, add your console's keys file " +
        "(aes_keys.txt) as firmware on your RomM server's Nintendo 3DS platform, then sync and try again. " +
        "A decrypted copy of the game also works.";

    /// <summary>Where the keys can be read from: this launch's firmware download first, else what was installed earlier.</summary>
    public static string? FindKeysFile(IEnumerable<string> firmware, string sysdataDir) =>
        firmware.FirstOrDefault(f => Path.GetFileName(f).Equals("aes_keys.txt", StringComparison.OrdinalIgnoreCase))
        ?? (File.Exists(Path.Combine(sysdataDir, "aes_keys.txt")) ? Path.Combine(sysdataDir, "aes_keys.txt") : null);

    public static string? FindSeedDb(IEnumerable<string> firmware, string sysdataDir) =>
        firmware.FirstOrDefault(f => Path.GetFileName(f).Equals("seeddb.bin", StringComparison.OrdinalIgnoreCase))
        ?? (File.Exists(Path.Combine(sysdataDir, "seeddb.bin")) ? Path.Combine(sysdataDir, "seeddb.bin") : null);
}
