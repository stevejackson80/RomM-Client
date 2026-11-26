using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Tools for drawing a controller from a picture of the real one (see the platform-work skill). Nothing here runs unless its environment
/// variable is set, so the tests are no-ops in a normal run. <c>ROMM_PICTURE_TRACE</c> traces the picture's silhouette and writes the
/// outline as path data, <c>ROMM_PICTURE_CHECK</c> scores a drawing's outline against the silhouette (and saves where they differ), and
/// <c>ROMM_PICTURE_OVERLAY</c> draws the whole drawing over the picture. All three read the picture's own pixels; nothing is estimated by eye.
/// </summary>
public sealed class ControllerPictureTools
{
    private static readonly int[] Dx = [1, 1, 0, -1, -1, -1, 0, 1];
    private static readonly int[] Dy = [0, 1, 1, 1, 0, -1, -1, -1];

    /// <summary>The picture's size and its pixels (blue, green, red, alpha).</summary>
    private static (int W, int H, byte[] Px) Load(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        {
            Bitmap bmp = new(stream);
            int w = bmp.PixelSize.Width, h = bmp.PixelSize.Height, stride = w * 4;
            IntPtr buffer = Marshal.AllocHGlobal(stride * h);
            try
            {
                bmp.CopyPixels(new PixelRect(0, 0, w, h), buffer, stride * h, stride);
                byte[] px = new byte[stride * h];
                Marshal.Copy(buffer, px, 0, px.Length);
                return (w, h, px);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    /// <summary>
    /// The shape of the thing in the picture: every pixel that differs from the background colour (the mean of the four corners) by more than
    /// <paramref name="threshold"/> in any channel, with the rectangles in <paramref name="cuts"/> (a cable, a stand) taken out, holes filled
    /// (anything the background cannot reach) and only the largest piece kept.
    /// </summary>
    private static bool[] Silhouette(int w, int h, byte[] px, int threshold, IReadOnlyList<int[]> cuts, int step, IReadOnlyList<int[]> zones)
    {
        int[] bg = new int[3];
        int count = 0;
        foreach ((int cx, int cy) in new[] { (0, 0), (w - 6, 0), (0, h - 6), (w - 6, h - 6) })
        {
            for (int y = cy; y < cy + 6; y++)
            {
                for (int x = cx; x < cx + 6; x++)
                {
                    for (int c = 0; c < 3; c++) bg[c] += px[(y * w + x) * 4 + c];
                    count++;
                }
            }
        }
        for (int c = 0; c < 3; c++) bg[c] /= count;
        bool[] ink = new bool[w * h];
        int[] limit = new int[w * h];
        Array.Fill(limit, threshold);
        foreach (int[] z in zones)
            for (int y = Math.Max(0, z[1]); y <= Math.Min(h - 1, z[3]); y++)
                for (int x = Math.Max(0, z[0]); x <= Math.Min(w - 1, z[2]); x++) limit[y * w + x] = z[4];
        for (int i = 0; i < w * h; i++)
        {
            for (int c = 0; c < 3; c++) if (Math.Abs(px[i * 4 + c] - bg[c]) > limit[i]) { ink[i] = true; break; }
        }
        bool[] cut = new bool[w * h];
        foreach (int[] r in cuts)
        {
            for (int y = Math.Max(0, r[1]); y <= Math.Min(h - 1, r[3]); y++)
                for (int x = Math.Max(0, r[0]); x <= Math.Min(w - 1, r[2]); x++) { ink[y * w + x] = false; cut[y * w + x] = true; }
        }
        bool[] reach = new bool[w * h];
        Queue<int> queue = new();
        void Seed(int x, int y) { int i = y * w + x; if (!ink[i] && !reach[i]) { reach[i] = true; queue.Enqueue(i); } }
        // The background spreads from the border over pixels close to the background colour, and (when a step is given) only across changes
        // no bigger than the step between neighbours: soft shadows and gradients are background, a crisp edge is not.
        void Grow(int from, int x, int y)
        {
            int j = y * w + x;
            if (reach[j] || ink[j]) return;
            if (!cut[j])
            {
                for (int c = 0; c < 3; c++) if (Math.Abs(px[from * 4 + c] - px[j * 4 + c]) > step) return;
            }
            reach[j] = true;
            queue.Enqueue(j);
        }
        for (int x = 0; x < w; x++) { Seed(x, 0); Seed(x, h - 1); }
        for (int y = 0; y < h; y++) { Seed(0, y); Seed(w - 1, y); }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue(), x = i % w, y = i / w;
            if (x > 0) Grow(i, x - 1, y);
            if (x < w - 1) Grow(i, x + 1, y);
            if (y > 0) Grow(i, x, y - 1);
            if (y < h - 1) Grow(i, x, y + 1);
        }
        bool[] shape = new bool[w * h];
        for (int i = 0; i < w * h; i++) shape[i] = !reach[i];
        return Largest(shape, w, h);
    }

    /// <summary>Only the biggest connected piece of <paramref name="shape"/> (eight-way), so stray specks and shadows are dropped.</summary>
    private static bool[] Largest(bool[] shape, int w, int h)
    {
        int[] label = new int[w * h];
        int best = 0, bestSize = 0, next = 0;
        for (int start = 0; start < w * h; start++)
        {
            if (!shape[start] || label[start] != 0) continue;
            next++;
            int size = 0;
            Queue<int> queue = new();
            queue.Enqueue(start);
            label[start] = next;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                size++;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Dx[d], ny = y + Dy[d];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int j = ny * w + nx;
                    if (shape[j] && label[j] == 0) { label[j] = next; queue.Enqueue(j); }
                }
            }
            if (size > bestSize) { bestSize = size; best = next; }
        }
        bool[] result = new bool[w * h];
        for (int i = 0; i < w * h; i++) result[i] = label[i] == best;
        return result;
    }

    /// <summary>The pixels along the outer edge of <paramref name="m"/>, in order round it (Moore-neighbour tracing, clockwise on screen).</summary>
    private static List<(double X, double Y)> Contour(bool[] m, int w, int h)
    {
        bool Set(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && m[y * w + x];
        int sx = -1, sy = -1;
        for (int i = 0; i < w * h && sx < 0; i++) if (m[i]) { sx = i % w; sy = i / w; }
        List<(double, double)> points = [(sx, sy)];
        int cx = sx, cy = sy, back = 4;   // the pixel to the west of the first one is empty
        for (int guard = 0; guard < w * h * 4; guard++)
        {
            int found = -1;
            for (int i = 1; i <= 8; i++)
            {
                int d = (back + i) % 8;
                if (Set(cx + Dx[d], cy + Dy[d])) { found = d; break; }
            }
            if (found < 0) break;
            int pd = (found + 7) % 8;
            int px = cx + Dx[pd], py = cy + Dy[pd];
            cx += Dx[found]; cy += Dy[found];
            for (int j = 0; j < 8; j++) if (cx + Dx[j] == px && cy + Dy[j] == py) { back = j; break; }
            if (cx == sx && cy == sy) break;
            points.Add((cx, cy));
        }
        return points;
    }

    /// <summary>Douglas-Peucker: the fewest points that keep the closed outline within <paramref name="epsilon"/> pixels of the traced one.</summary>
    private static List<(double X, double Y)> Simplify(List<(double X, double Y)> ring, double epsilon)
    {
        int far = 0;
        double fd = -1;
        for (int i = 1; i < ring.Count; i++)
        {
            double d = Math.Pow(ring[i].X - ring[0].X, 2) + Math.Pow(ring[i].Y - ring[0].Y, 2);
            if (d > fd) { fd = d; far = i; }
        }
        List<(double X, double Y)> a = Run(ring, 0, far, epsilon), b = Run(ring.Concat([ring[0]]).ToList(), far, ring.Count, epsilon);
        a.RemoveAt(a.Count - 1);
        b.RemoveAt(b.Count - 1);
        a.AddRange(b);
        return a;
    }

    private static List<(double X, double Y)> Run(List<(double X, double Y)> p, int from, int to, double epsilon)
    {
        double max = 0;
        int index = -1;
        (double ax, double ay) = p[from];
        (double bx, double by) = p[to];
        double len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        for (int i = from + 1; i < to; i++)
        {
            double d = len < 1e-9 ? Math.Sqrt(Math.Pow(p[i].X - ax, 2) + Math.Pow(p[i].Y - ay, 2))
                : Math.Abs((bx - ax) * (ay - p[i].Y) - (ax - p[i].X) * (by - ay)) / len;
            if (d > max) { max = d; index = i; }
        }
        if (max <= epsilon || index < 0) return [p[from], p[to]];
        List<(double X, double Y)> left = Run(p, from, index, epsilon), right = Run(p, index, to, epsilon);
        left.RemoveAt(left.Count - 1);
        left.AddRange(right);
        return left;
    }

    /// <summary>The optional last setting of a trace or check: the biggest change between neighbouring pixels the background may spread across (255 = any).</summary>
    private static int StepOf(string[] p) => p.Length > 10 ? int.Parse(p[10]) : 255;

    /// <summary>The optional last-but-one setting of a trace or check: the radius, in picture pixels, of the majority filter that rubs out speckle and ragged edges (0 = none).</summary>
    private static int RadiusOf(string[] p) => p.Length > 11 ? int.Parse(p[11]) : 0;

    /// <summary>Each pixel becomes whatever most of the pixels within <paramref name="radius"/> of it are (a box majority filter): speckle, a shadow's ragged edge and JPEG noise go, an edge stays where it is.</summary>
    private static bool[] Smooth(bool[] shape, int w, int h, int radius)
    {
        if (radius <= 0) return shape;
        int[] sum = new int[(w + 1) * (h + 1)];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                sum[(y + 1) * (w + 1) + x + 1] = (shape[y * w + x] ? 1 : 0) + sum[y * (w + 1) + x + 1] + sum[(y + 1) * (w + 1) + x] - sum[y * (w + 1) + x];
        bool[] result = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - radius), y1 = Math.Min(h, y + radius + 1);
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Max(0, x - radius), x1 = Math.Min(w, x + radius + 1);
                int count = sum[y1 * (w + 1) + x1] - sum[y0 * (w + 1) + x1] - sum[y1 * (w + 1) + x0] + sum[y0 * (w + 1) + x0];
                result[y * w + x] = count * 2 > (x1 - x0) * (y1 - y0);
            }
        }
        return Largest(result, w, h);
    }

    /// <summary>The optional last setting of a trace or check: zones (<c>x0,y0,x1,y1,threshold;...</c>) where a different colour threshold applies, for a pale part of the pad (a grey trigger) that a dark body's threshold would miss, in a place a reflection cannot reach.</summary>
    private static List<int[]> ZonesOf(string[] p) => p.Length > 12 ? ParseCuts(p[12]) : [];

    private static List<int[]> ParseCuts(string text) =>
        text.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(',').Select(int.Parse).ToArray()).ToList();

    private static string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>
    /// ROMM_PICTURE_TRACE = picture|output file|scale|canvas cx|picture cx|canvas cy|picture cy|colour threshold|cuts|tolerance|step|smoothing radius. Writes the outline
    /// of the silhouette as path data in drawing units (<c>M x,y L x,y ... Z</c>), the picture's size and the silhouette's extent. A drawing unit
    /// is <c>canvas cx + (picture x - picture cx) * scale</c>. Cuts are <c>x0,y0,x1,y1;...</c> rectangles to ignore (a cable); tolerance is in
    /// picture pixels (0.8 is strict).
    /// </summary>
    [Fact]
    public void Trace_the_outline_of_a_picture()
    {
        if (Environment.GetEnvironmentVariable("ROMM_PICTURE_TRACE") is not { Length: > 0 } spec) return;
        string[] p = spec.Split('|');
        double s = double.Parse(p[2], CultureInfo.InvariantCulture), ccx = double.Parse(p[3], CultureInfo.InvariantCulture), pcx = double.Parse(p[4], CultureInfo.InvariantCulture);
        double ccy = double.Parse(p[5], CultureInfo.InvariantCulture), pcy = double.Parse(p[6], CultureInfo.InvariantCulture);
        Headless.Run(() =>
        {
            (int w, int h, byte[] px) = Load(p[0]);
            bool[] shape = Smooth(Silhouette(w, h, px, int.Parse(p[7]), ParseCuts(p[8]), StepOf(p), ZonesOf(p)), w, h, RadiusOf(p));
            List<(double X, double Y)> ring = Contour(shape, w, h);
            List<(double X, double Y)> poly = Simplify(ring, double.Parse(p[9], CultureInfo.InvariantCulture));
            int minX = w, maxX = 0, minY = h, maxY = 0, area = 0;
            for (int i = 0; i < w * h; i++) if (shape[i]) { area++; minX = Math.Min(minX, i % w); maxX = Math.Max(maxX, i % w); minY = Math.Min(minY, i / w); maxY = Math.Max(maxY, i / w); }
            StringBuilder sb = new();
            sb.AppendLine($"picture {w} x {h}; silhouette x {minX}..{maxX}, y {minY}..{maxY} ({maxX - minX + 1} x {maxY - minY + 1}), area {area}px; outline {ring.Count}px simplified to {poly.Count} points");
            StringBuilder path = new();
            for (int i = 0; i < poly.Count; i++)
                path.Append(i == 0 ? "M " : " L ").Append(F(ccx + (poly[i].X + 0.5 - pcx) * s)).Append(',').Append(F(ccy + (poly[i].Y + 0.5 - pcy) * s));
            sb.AppendLine(path.Append(" Z").ToString());
            File.WriteAllText(p[1], sb.ToString());
        });
    }

    /// <summary>
    /// ROMM_PICTURE_CHECK = platform|picture|scale|canvas cx|picture cx|canvas cy|picture cy|colour threshold|cuts|output folder. Scores the
    /// union of the platform's outlines in <see cref="ControllerArt"/> against the picture's silhouette: the share of the combined area they
    /// have in common (1 is exact) and the pixels where only one has ink, written to <c>check-platform.txt</c> and <c>check-platform.png</c>
    /// (white both, red only the drawing, blue only the picture).
    /// </summary>
    [Fact]
    public void Score_a_drawings_outline_against_the_picture()
    {
        if (Environment.GetEnvironmentVariable("ROMM_PICTURE_CHECK") is not { Length: > 0 } spec) return;
        string[] p = spec.Split('|');
        double s = double.Parse(p[2], CultureInfo.InvariantCulture), ccx = double.Parse(p[3], CultureInfo.InvariantCulture), pcx = double.Parse(p[4], CultureInfo.InvariantCulture);
        double ccy = double.Parse(p[5], CultureInfo.InvariantCulture), pcy = double.Parse(p[6], CultureInfo.InvariantCulture);
        Headless.Run(() =>
        {
            Art art = ControllerArt.For(p[0])!;
            (int w, int h, byte[] px) = Load(p[1]);
            bool[] shape = Smooth(Silhouette(w, h, px, int.Parse(p[7]), ParseCuts(p[8]), StepOf(p), ZonesOf(p)), w, h, RadiusOf(p));
            List<Geometry> geometry = (art.Outlines ?? []).Select(o => Geometry.Parse(o)).ToList();
            geometry.AddRange(art.Body.Select(b => (Geometry)new RectangleGeometry(new Rect(b.X, b.Y, b.Width, b.Height), b.Radius, b.Radius)));
            int both = 0, onlyArt = 0, onlyPicture = 0;
            byte[] image = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Point at = new(ccx + (x + 0.5 - pcx) * s, ccy + (y + 0.5 - pcy) * s);
                    bool drawn = geometry.Any(g => g.FillContains(at));
                    bool real = shape[y * w + x];
                    int i = (y * w + x) * 4;
                    (byte b, byte g, byte r) = drawn && real ? ((byte)255, (byte)255, (byte)255) : drawn ? ((byte)60, (byte)60, (byte)230) : real ? ((byte)230, (byte)120, (byte)60) : ((byte)40, (byte)40, (byte)40);
                    image[i] = b; image[i + 1] = g; image[i + 2] = r; image[i + 3] = 255;
                    if (drawn && real) both++; else if (drawn) onlyArt++; else if (real) onlyPicture++;
                }
            }
            double score = (double)both / Math.Max(1, both + onlyArt + onlyPicture);
            Directory.CreateDirectory(p[9]);
            File.WriteAllText(Path.Combine(p[9], $"check-{p[0]}.txt"),
                $"{p[0]}: outline score {score:0.0000} (1 is exact); both {both}px, only the drawing {onlyArt}px, only the picture {onlyPicture}px{Environment.NewLine}");
            using (WriteableBitmap bmp = new(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque))
            {
                using (ILockedFramebuffer fb = bmp.Lock()) { Marshal.Copy(image, 0, fb.Address, image.Length); }
#pragma warning disable CS0618
                bmp.Save(Path.Combine(p[9], $"check-{p[0]}.png"));
#pragma warning restore CS0618
            }
        });
    }

    /// <summary>
    /// ROMM_PICTURE_OVERLAY = platform|picture|scale|canvas cx|picture cx|canvas cy|picture cy|output folder. Draws the platform's whole drawing
    /// (outlines and body in red, controls in green, plates in orange) over the picture and saves <c>overlay-platform.png</c>.
    /// </summary>
    [Fact]
    public void Draw_a_drawing_over_its_picture()
    {
        if (Environment.GetEnvironmentVariable("ROMM_PICTURE_OVERLAY") is not { Length: > 0 } spec) return;
        string[] p = spec.Split('|');
        double s = double.Parse(p[2], CultureInfo.InvariantCulture), ccx = double.Parse(p[3], CultureInfo.InvariantCulture), pcx = double.Parse(p[4], CultureInfo.InvariantCulture);
        double ccy = double.Parse(p[5], CultureInfo.InvariantCulture), pcy = double.Parse(p[6], CultureInfo.InvariantCulture);
        Headless.Run(() =>
        {
            Art art = ControllerArt.For(p[0])!;
            using (FileStream stream = File.OpenRead(p[1]))
            {
                Bitmap photo = new(stream);
                double zoom = p.Length > 8 ? double.Parse(p[8], CultureInfo.InvariantCulture) : 1;
                Canvas canvas = new() { Width = photo.PixelSize.Width * zoom, Height = photo.PixelSize.Height * zoom, Background = Brushes.White };
                canvas.Children.Add(new Image { Source = photo, Width = canvas.Width, Height = canvas.Height });
                Matrix toPicture = Matrix.CreateScale(1 / s, 1 / s) * Matrix.CreateTranslation(pcx - ccx / s, pcy - ccy / s) * Matrix.CreateScale(zoom, zoom);
                void Add(Geometry g, IBrush brush, double width) =>
                    canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = g, Stroke = brush, StrokeThickness = width * s * zoom, RenderTransform = new MatrixTransform(toPicture), RenderTransformOrigin = RelativePoint.TopLeft });
                foreach (string outline in art.Outlines ?? []) Add(Geometry.Parse(outline), Brushes.Red, 3);
                foreach (Part b in art.Body) Add(new RectangleGeometry(new Rect(b.X, b.Y, b.Width, b.Height), b.Radius, b.Radius), Brushes.Red, 3);
                foreach (Spot spot in art.Spots) Add(spot.Round ? new EllipseGeometry(spot.Rect) : new RectangleGeometry(spot.Rect, 7, 7), Brushes.Lime, 3);
                foreach (Part d in art.Decor) Add(new RectangleGeometry(new Rect(d.X, d.Y, d.Width, d.Height), d.Radius, d.Radius), Brushes.Orange, 3);
                Window window = new() { Width = canvas.Width, Height = canvas.Height, Content = canvas };
                window.Show();
                for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                Directory.CreateDirectory(p[7]);
#pragma warning disable CS0618
                window.CaptureRenderedFrame()?.Save(Path.Combine(p[7], $"overlay-{p[0]}.png"));
#pragma warning restore CS0618
                window.Close();
            }
        });
    }
}
