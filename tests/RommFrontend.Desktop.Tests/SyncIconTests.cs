using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Tests;

public sealed class SyncIconTests
{
    [Fact]
    public void The_sync_icon_is_centred_on_the_point_it_turns_about() => Headless.Run(() =>
    {
        var bounds = ((Avalonia.Controls.Shapes.Path)Icons.Make("sync", 64)).Data!.Bounds;
        Assert.InRange(bounds.Center.X, 11.9, 12.1);
        Assert.InRange(bounds.Center.Y, 11.9, 12.1);
    });
}
