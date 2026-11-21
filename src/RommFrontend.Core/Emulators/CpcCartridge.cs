namespace RommFrontend.Core.Emulators;

/// <summary>
/// Amstrad CPC games for the Caprice32 core. Three things have to be right for a CPC Plus / GX4000 cartridge (Burnin' Rubber, for one):
/// the core loads a cartridge only as a ".cpr" file (a RIFF file of 16 KB banks), so a raw ".bin" dump is wrapped as one; the cartridge
/// runs only on the CPC 6128+ model, which in turn draws only in 24-bit colour; and the core cannot open a file whose name has an
/// apostrophe (it builds its own command line from the path), so a file with one is started from a copy without it.
/// </summary>
public static class CpcCartridge
{
    private const int BankSize = 16 * 1024;
    private const int MaxBanks = 32;
    private const string PlusModel = "6128+ (experimental)";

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

    /// <summary>True when the game is a cartridge: a ".cpr", or a raw dump that becomes one.</summary>
    public static bool IsCartridge(string path) =>
        string.Equals(Path.GetExtension(path), ".cpr", StringComparison.OrdinalIgnoreCase) || IsRawCartridge(path);

    /// <summary>What the core is started with: a raw cartridge dump as a ".cpr", and a name without quote marks.</summary>
    public static string Launchable(string romPath)
    {
        var path = romPath;
        if (IsRawCartridge(path)) path = WrapAsCpr(path);
        var safe = SafeName(path);
        if (safe != path)
        {
            if (!File.Exists(safe) || File.GetLastWriteTimeUtc(safe) < File.GetLastWriteTimeUtc(path)) File.Copy(path, safe, overwrite: true);
            path = safe;
        }
        return path;
    }

    /// <summary>The same path with the quote marks taken out of the file name.</summary>
    internal static string SafeName(string path)
    {
        var name = Path.GetFileName(path);
        var safe = name.Replace("'", "").Replace("\"", "");
        return safe == name ? path : Path.Combine(Path.GetDirectoryName(path)!, safe);
    }

    private static string WrapAsCpr(string romPath)
    {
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

    /// <summary>
    /// Sets the core's options for the game about to start (in the core's own options file under RetroArch's config folder): a cartridge
    /// needs the CPC 6128+ model in 24-bit colour; for anything else, that pair, if an earlier cartridge left it, goes back to the
    /// 6128 in 16-bit colour. A model or colour depth the player chose in some other combination is left alone.
    /// </summary>
    public static void ApplyCoreOptions(string installDir, bool cartridge)
    {
        var file = Path.Combine(installDir, "config", "cap32", "cap32.opt");
        var cfg = new FlatCfg(file);
        if (cartridge)
        {
            cfg.Set("cap32_model", PlusModel);
            cfg.Set("cap32_gfx_colors", "24bit");
        }
        else if (File.Exists(file))
        {
            var text = File.ReadAllText(file);
            if (text.Contains($"cap32_model = \"{PlusModel}\"") && text.Contains("cap32_gfx_colors = \"24bit\""))
            {
                cfg.Set("cap32_model", "6128");
                cfg.Set("cap32_gfx_colors", "16bit");
            }
            else return;
        }
        else return;
        cfg.Save();
    }
}
