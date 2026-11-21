namespace RommFrontend.Core.Emulators;

/// <summary>
/// Amstrad CPC Plus / GX4000 cartridges. The Caprice32 core loads a cartridge only as a ".cpr" file (a RIFF file of 16 KB banks); a game
/// the server keeps as a raw ".bin" dump of the banks (Burnin' Rubber, for one) would otherwise start at the BASIC prompt.
/// </summary>
public static class CpcCartridge
{
    private const int BankSize = 16 * 1024;
    private const int MaxBanks = 32;

    /// <summary>True for a ".bin" that is a whole number of 16 KB banks (at most 512 KB) and not already a RIFF/CPR file.</summary>
    public static bool IsRawCartridge(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".bin", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
        var length = new FileInfo(path).Length;
        if (length < BankSize || length > BankSize * MaxBanks || length % BankSize != 0) return false;
        using var f = File.OpenRead(path);
        var head = new byte[4];
        return f.Read(head, 0, 4) == 4 && System.Text.Encoding.ASCII.GetString(head) != "RIFF";
    }

    /// <summary>
    /// What to start the core with: a raw cartridge dump becomes a ".cpr" beside it (made once, reused); anything else is the file itself.
    /// </summary>
    public static string Launchable(string romPath)
    {
        if (!IsRawCartridge(romPath)) return romPath;
        var cpr = Path.ChangeExtension(romPath, ".cpr");
        if (File.Exists(cpr) && File.GetLastWriteTimeUtc(cpr) >= File.GetLastWriteTimeUtc(romPath)) return cpr;

        var data = File.ReadAllBytes(romPath);
        var banks = data.Length / BankSize;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(4 + banks * (8 + BankSize));
        w.Write("AMS!"u8);
        for (var i = 0; i < banks; i++)
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes($"cb{i:00}"));
            w.Write(BankSize);
            w.Write(data, i * BankSize, BankSize);
        }
        w.Flush();
        var temp = cpr + ".tmp";
        File.WriteAllBytes(temp, ms.ToArray());
        File.Move(temp, cpr, overwrite: true);
        return cpr;
    }
}
