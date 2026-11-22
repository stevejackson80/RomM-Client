using Avalonia.Media.Imaging;

namespace RommFrontend.Desktop.Ui;

/// <summary>Loads pictures from disk for the screens.</summary>
internal static class Images
{
    /// <summary>Loads a picture from disk at a limited decoded width, so large covers don't use much memory.</summary>
    public static Bitmap? Load(string path, int decodeWidth)
    {
        try
        {
            using (FileStream stream = File.OpenRead(path))
            {
                return Bitmap.DecodeToWidth(stream, decodeWidth);
            }
        }
        catch (Exception) { return null; }   // a missing or damaged picture just leaves the placeholder
    }

    /// <summary>Loads a picture at its own size (platform icons).</summary>
    public static Bitmap? LoadFull(string path)
    {
        try
        {
            using (FileStream stream = File.OpenRead(path))
            {
                return new Bitmap(stream);
            }
        }
        catch (Exception) { return null; }
    }
}
