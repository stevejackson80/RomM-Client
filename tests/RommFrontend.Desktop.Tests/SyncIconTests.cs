using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for sync icon.</summary>
public sealed class SyncIconTests
{
    /// <summary>Where the middle of the drawn icon is when it is turned by <paramref name="angle"/> (the average place of its bright pixels).</summary>
    private static (double X, double Y) DrawnCentre(double size, double angle)
    {
        Border icon = new()
        {
            RenderTransform = new RotateTransform(angle), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = Icons.Make("sync", size, Brushes.White, 2.4),
        };
        Window window = new() { Width = 300, Height = 300, Content = new Grid { Background = Brushes.Black, Children = { icon } } };
        window.Show();
        for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
#pragma warning disable CS0618
        WriteableBitmap frame = window.CaptureRenderedFrame()!;
#pragma warning restore CS0618
        double sum = 0, sx = 0, sy = 0;
        using (ILockedFramebuffer fb = frame.Lock())
        {
            for (int y = 0; y < fb.Size.Height; y++)
                for (int x = 0; x < fb.Size.Width; x++)
                {
                    int p = System.Runtime.InteropServices.Marshal.ReadInt32(fb.Address, y * fb.RowBytes + x * 4);
                    double light = (p & 0xFF) / 255.0;   // blue channel: white on black
                    sum += light; sx += light * x; sy += light * y;
                }
        }
        window.Close();
        return (sx / sum, sy / sum);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(22)]
    public void The_sync_icon_stays_put_while_it_turns(double size) => Headless.Run(() =>
    {
        List<(double X, double Y)> centres = Enumerable.Range(0, 24).Select(i => DrawnCentre(size, i * 15)).ToList();
        (double X, double Y) mid = (X: centres.Average(c => c.X), Y: centres.Average(c => c.Y));
        double worst = centres.Max(c => Math.Sqrt((c.X - mid.X) * (c.X - mid.X) + (c.Y - mid.Y) * (c.Y - mid.Y)));
        Assert.True(worst < size / 64 * 0.5, $"the icon's middle moves by up to {worst:0.00} px as it turns");
    });
}
