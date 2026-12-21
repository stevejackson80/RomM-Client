using Avalonia.Controls;
using Avalonia.Threading;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Every console's own controller has a drawing that matches it, and the RetroArch-wide Controls switch is on the RetroArch page.</summary>
public sealed class ControllerArtTests
{
    private static IEnumerable<string> Platforms() =>
        PlatformCatalog.RetroArchCoreOptions.Keys.Concat(["psx", "ps2", "ps3", "psp", "wii", "ngc", "wiiu", "3ds", "nds", "xbox", "xbox360"]).Distinct();

    [Fact]
    public void A_drawing_has_a_spot_for_every_control_of_its_controller_and_no_other()
    {
        foreach (string platform in Platforms())
        {
            Art? art = ControllerArt.For(platform);
            if (art is null) continue;
            List<string> slots = PlatformControllers.For(platform).Slots.Select(s => s.Id).Order().ToList();
            List<string> spots = art.Spots.Select(s => s.Slot).Order().ToList();
            Assert.True(slots.SequenceEqual(spots), $"{platform}: controls [{string.Join(",", slots)}] but spots [{string.Join(",", spots)}]");
        }
    }

    [Fact]
    public void A_pad_with_outlines_draws_them_and_keeps_them_and_every_control_on_the_canvas()
    {
        Headless.Run(() =>
        {
            int drawn = 0;
            foreach (string platform in Platforms())
            {
                if (ControllerArt.For(platform) is not { Outlines: { Count: > 0 } outlines } art) continue;
                drawn++;
                foreach (string outline in outlines)
                {
                    Avalonia.Rect bounds = Avalonia.Media.Geometry.Parse(outline).Bounds;
                    Assert.True(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= ControllerDiagram.DrawingWidth && bounds.Bottom <= ControllerDiagram.DrawingHeight, $"{platform}: outline {bounds}");
                }
                // The outlines are the silhouette traced from the picture (the Wii Remote and its Nunchuk have one each, with the pointer between
                // them); every control sits within the area they cover together.
                Avalonia.Rect body = outlines.Select(o => Avalonia.Media.Geometry.Parse(o).Bounds).Aggregate((a, b) => a.Union(b));
                foreach (Spot spot in art.Spots)
                    Assert.True(body.Inflate(40).Contains(spot.Rect.Center), $"{platform}: {spot.Slot} is far outside the body");
                ControllerDiagram diagram = new(art);
                Assert.Contains(diagram.Children, c => c is Avalonia.Controls.Shapes.Path);
            }
            Assert.True(drawn >= 10, "the pads with traced outlines are drawn");
        });
    }

    [Fact]
    public void A_console_with_its_own_controller_does_not_look_like_an_Xbox_pad()
    {
        // These used to be drawn on the standard gamepad; each now has a drawing of its own (the SG-1000 and SC-3000 are drawn from photos of the SJ-150 and SJ-200).
        foreach (string? platform in new[]
                 { "atari2600", "atari5200", "atari7800", "lynx", "tg16", "pc-fx", "neogeo", "arcade", "3do", "virtualboy", "ngp", "wonderswan", "colecovision", "saturn", "wiiu", "c64", "amiga",
                   "amiga-cd32", "intellivision", "vectrex", "pokemini", "philips-cd-i", "odyssey-2", "supervision", "sg1000", "sc3000", "odyssey" })
            Assert.NotNull(ControllerArt.For(platform));
        Assert.NotNull(ControllerArt.For("game-boy-pocket"));   // another name for the Game Boy
        Assert.NotNull(ControllerArt.For("atari-2600-plus"));
    }

    [Fact]
    public void Every_platform_has_its_own_controller_and_drawing_except_those_with_no_pad_of_their_own()
    {
        List<string> all = EmulatorCatalog.All.SelectMany(e => e.Platforms).Distinct().ToList();
        // The Commodore PET is a keyboard computer, and DOS and Doom are played with the keyboard and mouse: a standard gamepad is right for them.
        List<string> generic = all.Where(p => !PlatformControllers.HasOwn(p)).Order().ToList();
        Assert.Equal(["cpet", "doom", "dos"], generic);
        // Everything else has a drawing as well as a controller of its own (the test above checks that the two agree).
        Assert.All(all.Except(generic), p => Assert.NotNull(ControllerArt.For(p)));
        Assert.All(generic, p => Assert.Null(ControllerArt.For(p)));
    }

    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    [Fact]
    public void The_RetroArch_page_has_one_Controls_switch_for_every_platform() => Headless.Run(() =>
    {
        AppSettings settings = Fixture.Services.Settings;
        try
        {
            settings.ControllerModes.Clear();
            MainWindow w = Open();
            w.ShowTab(MainWindow.EmulatorsTab);
            Settle();
            // RetroArch is the first emulator listed, after the two tools
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Accept); Settle();                      // opens RetroArch
            List<string> page = Texts(w);
            Assert.Contains("Controls for every RetroArch platform", page);
            Assert.Contains("Emulator's own", page);                       // the value beside it: nothing is Custom

            w.OnAction(InputAction.Accept); Settle();                      // the switch
            List<string> menu = Texts(w);
            Assert.Contains("Emulator's own (default)", menu);
            Assert.Contains(menu, t => t.Contains("what you have remapped for a platform is kept"));
            w.OnAction(InputAction.Down); Settle();
            w.OnAction(InputAction.Accept); Settle();                      // Custom
            IReadOnlyList<string> retro = Fixture.Services.Emulators.RetroArchPlatforms();
            Assert.NotEmpty(retro);
            Assert.All(retro, p => Assert.Equal(ControllerMode.Custom, settings.ControllerModeFor(p)));
            Assert.Contains("Custom", Texts(w));                           // and the row now says so
            w.OnAction(InputAction.Back); Settle();
        }
        finally { settings.ControllerModes.Clear(); }
    });
}
