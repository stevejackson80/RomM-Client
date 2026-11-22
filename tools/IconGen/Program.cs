// Generates the application icon from vector geometry.
//   dotnet run --project tools/IconGen -- <output-dir>
// Writes app.ico (many sizes), app-1024.png (master) and icon-preview.png (contact sheet).
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IconGen;

/// <summary>Tests for program.</summary>
internal static class Program
{
    // Windows asks for 16/24/32/48/256 at 100-200% DPI plus 20/40/64/72/80/96/128 at other scales.
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 72, 80, 96, 128, 256];

    [STAThread]
    private static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : ".";
        Directory.CreateDirectory(outDir);

        List<(int Size, BitmapSource Bitmap)> frames = Sizes.Select(s => (Size: s, Bitmap: Render(s))).ToList();
        File.WriteAllBytes(Path.Combine(outDir, "app.ico"), BuildIco(frames));
        SavePng(Render(1024), Path.Combine(outDir, "app-1024.png"));
        SavePng(ContactSheet(frames), Path.Combine(outDir, "icon-preview.png"));
        Console.WriteLine($"Wrote {frames.Count} icon sizes to {Path.GetFullPath(outDir)}");
    }

    // ---------------------------------------------------------------- drawing

    private static Brush Hex(string c, double opacity = 1)
    {
        SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush Gradient(Point a, Point b, params (string color, double at)[] stops)
    {
        LinearGradientBrush g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
        foreach ((string color, double at) in stops) g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(color), at));
        g.Freeze();
        return g;
    }

    private static RectangleGeometry RoundRect(double x, double y, double w, double h, double r, double rotate = 0)
    {
        RectangleGeometry g = new RectangleGeometry(new Rect(x, y, w, h), r, r);
        if (rotate != 0) g.Transform = new RotateTransform(rotate, x + w / 2, y + h / 2);
        return g;
    }

    private static Geometry Union(params Geometry[] parts) =>
        parts.Skip(1).Aggregate(parts[0], (acc, g) => Geometry.Combine(acc, g, GeometryCombineMode.Union, null));

    /// <summary>Draws the icon in a 256x256 design space, simplified as the target size shrinks.</summary>
    private static BitmapSource Render(int size)
    {
        DrawingVisual dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            Draw(dc, size);
            dc.Pop();
        }

        RenderTargetBitmap rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void Draw(DrawingContext dc, int size)
    {
        bool tiny = size <= 24;
        bool small = size <= 48;

        // --- Tile: rounded square. Small sizes use nearly the whole canvas so the shape stays readable.
        double inset = tiny ? 1.5 : small ? 4 : 8;
        int radius = tiny ? 52 : 56;
        RectangleGeometry tile = RoundRect(inset, inset, 256 - 2 * inset, 256 - 2 * inset, radius);

        if (!small)
        {   // soft ground shadow
            dc.DrawGeometry(Hex("#000000", 0.18), null, RoundRect(inset + 2, inset + 7, 256 - 2 * inset - 4, 256 - 2 * inset - 4, radius));
        }
        dc.DrawGeometry(Gradient(new Point(0, 0), new Point(1, 1), ("#58B0FF", 0), ("#4C6BFF", 0.55), ("#6A3FE6", 1)), null, tile);

        // top gloss, clipped to the tile
        dc.PushClip(tile);
        // fades to nothing well inside the tile, so there is no visible edge
        dc.DrawRectangle(WhiteFade(0.22, 0.0), null, new Rect(0, 0, 256, 150));
        dc.Pop();

        // thin inner rim for definition on light backgrounds
        if (!tiny)
            dc.DrawGeometry(null, new Pen(Hex("#FFFFFF", 0.22), small ? 2 : 3), RoundRect(inset + 1.5, inset + 1.5, 253 - 2 * inset, 253 - 2 * inset, radius - 1.5));

        // --- Controller (centered; slightly enlarged at small sizes)
        double scale = tiny ? 1.22 : small ? 1.12 : 1.0;
        dc.PushTransform(new TranslateTransform(0, -12));
        dc.PushTransform(new ScaleTransform(scale, scale, 128, 150));

        Geometry body = Union(
            RoundRect(52, 86, 152, 70, 35),                 // main body
            RoundRect(80 - 25, 152 - 42, 50, 84, 25, 16),   // left grip
            RoundRect(176 - 25, 152 - 42, 50, 84, 25, -16), // right grip
            RoundRect(70, 76, 46, 24, 12),                  // left shoulder
            RoundRect(140, 76, 46, 24, 12));                // right shoulder

        if (!tiny)
            dc.DrawGeometry(Hex("#1B1F8F", 0.24), null, TranslatedCopy(body, 0, small ? 3 : 6)); // body shadow
        dc.DrawGeometry(Gradient(new Point(0.5, 0), new Point(0.5, 1), ("#FFFFFF", 0), ("#DDE7FF", 1)), null, body);

        Brush ink = Hex("#2E3FB5");
        if (tiny)
        {   // 16-24px: just a bold d-pad and two buttons
            dc.DrawGeometry(ink, null, Union(RoundRect(76, 108, 40, 16, 4), RoundRect(88, 96, 16, 40, 4)));
            dc.DrawEllipse(ink, null, new Point(160, 126), 11, 11);
            dc.DrawEllipse(Hex("#FFB347"), null, new Point(178, 108), 11, 11);
        }
        else
        {
            // d-pad (left) and face buttons (right) sit on the same horizontal axis with clear space between
            dc.DrawGeometry(ink, null, Union(RoundRect(74, 111, 36, 15, 4), RoundRect(84.5, 100.5, 15, 36, 4)));
            (double cx, double cy, double d, double r) = (168.0, 118.0, 13.0, small ? 8.0 : 7.5);
            dc.DrawEllipse(ink, null, new Point(cx, cy - d), r, r);
            dc.DrawEllipse(ink, null, new Point(cx - d, cy), r, r);
            dc.DrawEllipse(ink, null, new Point(cx + d, cy), r, r);
            dc.DrawEllipse(Hex("#FFB347"), null, new Point(cx, cy + d), r, r); // accented bottom button

            if (!small)
                dc.DrawEllipse(ink, null, new Point(128, 118), 7, 7); // home button
        }

        dc.Pop();
        dc.Pop();
    }

    private static Geometry TranslatedCopy(Geometry g, double dx, double dy)
    {
        Geometry copy = g.Clone();
        copy.Transform = new TranslateTransform(dx, dy);
        return copy;
    }

    /// <summary>Vertical white gradient between two alpha values (used for the tile gloss).</summary>
    private static LinearGradientBrush WhiteFade(double topAlpha, double bottomAlpha)
    {
        LinearGradientBrush g = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(topAlpha * 255), 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(bottomAlpha * 255), 255, 255, 255), 1));
        g.Freeze();
        return g;
    }

    // ---------------------------------------------------------------- output

    private static void SavePng(BitmapSource bmp, string path)
    {
        PngBitmapEncoder enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (FileStream fs = File.Create(path))
        {
            enc.Save(fs);
        }
    }

    private static byte[] Png(BitmapSource bmp)
    {
        PngBitmapEncoder enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (MemoryStream ms = new MemoryStream())
        {
            enc.Save(ms);
            return ms.ToArray();
        }
    }

    /// <summary>Classic 32-bit DIB (+ AND mask) frame. Most compatible for small sizes.</summary>
    private static byte[] Dib(BitmapSource bmp)
    {
        int w = bmp.PixelWidth, h = bmp.PixelHeight, stride = w * 4;
        byte[] px = new byte[stride * h];
        bmp.CopyPixels(px, stride, 0); // premultiplied BGRA

        using (MemoryStream ms = new MemoryStream())
        {
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
                bw.Write(0); bw.Write(stride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);

                for (int y = h - 1; y >= 0; y--) // bottom-up, straight (non-premultiplied) alpha
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * stride + x * 4;
                        int a = px[i + 3];
                        byte Un(byte c) => a == 0 ? (byte)0 : (byte)Math.Min(255, (c * 255 + a / 2) / a);
                        bw.Write(Un(px[i])); bw.Write(Un(px[i + 1])); bw.Write(Un(px[i + 2])); bw.Write((byte)a);
                    }

                int maskStride = ((w + 31) / 32) * 4; // 1bpp AND mask, all opaque (alpha channel does the work)
                bw.Write(new byte[maskStride * h]);
                return ms.ToArray();
            }
        }
    }

    private static byte[] BuildIco(List<(int Size, BitmapSource Bitmap)> frames)
    {
        // PNG for 128+ (keeps the file small and lossless); DIB below that for maximum compatibility.
        List<byte[]> data = frames.Select(f => f.Size >= 128 ? Png(f.Bitmap) : Dib(f.Bitmap)).ToList();

        using (MemoryStream ms = new MemoryStream())
        {
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((short)0); bw.Write((short)1); bw.Write((short)frames.Count);
                int offset = 6 + 16 * frames.Count;
                for (int i = 0; i < frames.Count; i++)
                {
                    int s = frames[i].Size;
                    bw.Write((byte)(s >= 256 ? 0 : s)); bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)0); bw.Write((byte)0); bw.Write((short)1); bw.Write((short)32);
                    bw.Write(data[i].Length); bw.Write(offset);
                    offset += data[i].Length;
                }
                foreach (byte[]? d in data) bw.Write(d);
                return ms.ToArray();
            }
        }
    }

    /// <summary>All sizes side by side on light and dark backgrounds, each at 1:1 pixels.</summary>
    private static BitmapSource ContactSheet(List<(int Size, BitmapSource Bitmap)> frames)
    {
        const int pad = 16;
        int width = frames.Sum(f => f.Size + pad) + pad;
        int height = 2 * (256 + 2 * pad);
        DrawingVisual dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Hex("#F3F3F3"), null, new Rect(0, 0, width, height / 2));
            dc.DrawRectangle(Hex("#1C1C1C"), null, new Rect(0, height / 2, width, height / 2));
            for (int row = 0; row < 2; row++)
            {
                int x = pad;
                foreach ((int size, BitmapSource bmp) in frames)
                {
                    dc.DrawImage(bmp, new Rect(x, row * height / 2 + pad + (256 - size), size, size));
                    x += size + pad;
                }
            }
        }
        RenderTargetBitmap rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
