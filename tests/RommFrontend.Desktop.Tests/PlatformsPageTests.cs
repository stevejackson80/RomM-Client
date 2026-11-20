using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class PlatformsPageTests
{
    private static MainWindow Open()
    {
        var window = new MainWindow(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    private static PlatformsView Page(MainWindow w) => w.GetVisualDescendants().OfType<PlatformsView>().Single();

    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    [Fact]
    public void The_platforms_are_under_a_heading_for_their_manufacturer() => Headless.Run(() =>
    {
        var w = Open();
        var texts = Texts(w);
        Assert.Contains("Nintendo", texts);
        Assert.Contains("Sega", texts);
        Assert.Contains("2 platforms", texts);   // Nintendo: the Wii and the Super Nintendo
        Assert.Contains("1 platform", texts);    // Sega
        Shot(w, "platforms-grouped");
    });

    [Fact]
    public void The_highlight_moves_across_and_between_the_groups() => Headless.Run(() =>
    {
        var w = Open();
        var page = Page(w);
        Assert.Equal("Nintendo Wii", page.SelectedTitle);

        Press(w, InputAction.Right);
        Assert.Equal("Super Nintendo", page.SelectedTitle);
        Press(w, InputAction.Right);                         // on into the next heading
        Assert.Equal("Sega Genesis", page.SelectedTitle);
        Press(w, InputAction.Left, InputAction.Left);
        Assert.Equal("Nintendo Wii", page.SelectedTitle);

        // At this width the tiles are in one column: down goes through the rows and over the next heading.
        Press(w, InputAction.Down);
        Assert.Equal("Super Nintendo", page.SelectedTitle);
        Press(w, InputAction.Down);
        Assert.Equal("Sega Genesis", page.SelectedTitle);
        Press(w, InputAction.Down);                          // the last one: nowhere further
        Assert.Equal("Sega Genesis", page.SelectedTitle);
        Press(w, InputAction.Up);
        Assert.Equal("Super Nintendo", page.SelectedTitle);
    });

    [Fact]
    public void Up_from_the_first_group_reaches_the_tab_bar() => Headless.Run(() =>
    {
        var w = Open();
        Press(w, InputAction.Up);                            // the bar takes the highlight; the platform stays
        Assert.Equal("Nintendo Wii", Page(w).SelectedTitle);
    });

    // ------------------------------------------------------------------ downloading ahead of time

    [Fact]
    public void An_emulator_that_is_not_installed_can_be_downloaded_from_the_platforms_options() => Headless.Run(() =>
    {
        var w = Open();
        Assert.Contains(Texts(w), t => t.Contains("download it from Options"));          // the panel says so

        Press(w, InputAction.Right, InputAction.Right);                                // Sega Genesis (RetroArch, not installed here)
        Press(w, InputAction.Options);
        var menu = Texts(w);
        Assert.Contains("Download RetroArch · Genesis Plus GX", menu);
        Assert.DoesNotContain("Check for emulator update", menu);                      // nothing installed to check
        Assert.Contains(menu, t => t.StartsWith(RommFrontend.Core.Emulators.EmulatorCatalog.RetroArch.ApproxSizeFor(Fixture.Services.Emulators.Host), StringComparison.Ordinal));   // the size differs between Windows and Linux

        Press(w, InputAction.Down, InputAction.Down, InputAction.Down, InputAction.Down, InputAction.Down, InputAction.Accept);   // the download row (after Emulator, Resume points, Controller, options and arguments)
        var question = Texts(w);
        Assert.Contains("Download emulator?", question);
        Assert.Contains(question, t => t.Contains("will be downloaded from its official source"));

        Press(w, InputAction.Back);                                                    // not now
        Assert.DoesNotContain("Download emulator?", Texts(w));
        Assert.Contains("Options", Texts(w));                                          // back in the platform's options
        Press(w, InputAction.Back);
    });
}
