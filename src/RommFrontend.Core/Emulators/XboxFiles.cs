namespace RommFrontend.Core.Emulators;

/// <summary>The three things xemu needs before it can boot, picked out of whatever the server holds as "firmware" for the Xbox platform.</summary>
public sealed record XboxFiles(string? Mcpx, string? Bios, string? Hdd)
{
    private static readonly long[] BiosSizes = [256 * 1024, 512 * 1024, 1024 * 1024];

    /// <summary>
    /// Sorts the platform's firmware files. The MCPX boot ROM is a tiny file (512 bytes; "mcpx" in the name), the BIOS
    /// is a 256 KB / 512 KB / 1 MB flash image (e.g. Complex_4627), and the hard disk is a qcow2 image.
    /// </summary>
    public static XboxFiles Classify(IEnumerable<string> files)
    {
        string? mcpx = null, bios = null, hdd = null;
        foreach (string f in files)
        {
            string name = Path.GetFileName(f);
            string ext = Path.GetExtension(f).ToLowerInvariant();
            long size;
            try { size = new FileInfo(f).Length; } catch (IOException) { continue; }

            if ((ext is ".qcow2" or ".qcow") || (name.Contains("hdd", StringComparison.OrdinalIgnoreCase) && size > 1024 * 1024))
                hdd ??= f;
            else if (name.Contains("mcpx", StringComparison.OrdinalIgnoreCase) || size is > 0 and <= 1024)
                mcpx ??= f;
            else if (((ext is ".bin" or ".rom") && Array.IndexOf(BiosSizes, size) >= 0) || name.Contains("bios", StringComparison.OrdinalIgnoreCase) || name.Contains("complex", StringComparison.OrdinalIgnoreCase))
                bios ??= f;
        }
        return new XboxFiles(mcpx, bios, hdd);
    }

    /// <summary>What to tell the player when something is missing, or null when xemu has everything it needs.</summary>
    public string? Problem()
    {
        List<string> missing = new();
        if (Mcpx is null) missing.Add("the MCPX boot ROM (mcpx_1.0.bin)");
        if (Bios is null) missing.Add("a modified BIOS (e.g. Complex_4627.bin)");
        if (Hdd is null) missing.Add("a hard disk image (.qcow2)");
        return missing.Count == 0 ? null
            : "xemu can't start yet. Add " + string.Join(", ", missing) + " as firmware on your RomM server's Xbox platform, then sync.";
    }
}
