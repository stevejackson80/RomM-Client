namespace RommFrontend.Desktop.Ui;

/// <summary>Turns a byte count into the short text shown to the player.</summary>
internal static class Format
{
    public static string Bytes(long bytes) => bytes switch
    {
        <= 0 => "",
        < 1L << 20 => $"{bytes / 1024.0:0} KB",
        < 1L << 30 => $"{bytes / 1048576.0:0.#} MB",
        _ => $"{bytes / 1073741824.0:0.##} GB",
    };
}
