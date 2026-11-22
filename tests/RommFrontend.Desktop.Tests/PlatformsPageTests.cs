using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for platforms page.</summary>
public sealed class PlatformsPageTests
{
    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 6; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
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
        MainWindow w = Open();
        List<string> texts = Texts(w);
        Assert.Contains("Nintendo", texts);
        Assert.Contains("Sega", texts);
        Assert.Contains("2 platforms", texts);   // Nintendo: the Wii and the Super Nintendo
        Assert.Contains("1 platform", texts);    // Sega
        Shot(w, "platforms-grouped");
    });

    [Fact]
    public void The_highlight_moves_across_and_between_the_groups() => Headless.Run(() =>
    {
        MainWindow w = Open();
        PlatformsView page = Page(w);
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
        MainWindow w = Open();
        Press(w, InputAction.Up);                            // the bar takes the highlight; the platform stays
        Assert.Equal("Nintendo Wii", Page(w).SelectedTitle);
    });

    // ------------------------------------------------------------------ downloading ahead of time

    [Fact]
    public void An_emulator_that_is_not_installed_can_be_downloaded_from_the_platforms_options() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Assert.Contains(Texts(w), t => t.Contains("download it from Options"));          // the panel says so

        Press(w, InputAction.Right, InputAction.Right);                                // Sega Genesis (RetroArch, not installed here)
        Press(w, InputAction.Options);
        List<string> menu = Texts(w);
        ActionsPage page = (RommFrontend.Desktop.Views.ActionsPage)w.FindControl<ContentControl>("ViewHost")!.Content!;
        Assert.Contains("Sega Genesis · emulators", menu);
        Assert.Contains("RetroArch · Genesis Plus GX · default", menu);
        Assert.Contains(menu, t => t.StartsWith("In use · Not installed · ", StringComparison.Ordinal));
        Assert.Contains(menu, t => t.Contains(RommFrontend.Core.Emulators.EmulatorCatalog.RetroArch.ApproxSizeFor(Fixture.Services.Emulators.Host), StringComparison.Ordinal));   // the size differs between Windows and Linux

        int row = page.Labels.ToList().FindIndex(l => l.StartsWith("RetroArch · Genesis Plus GX", StringComparison.Ordinal));
        Press(w, Enumerable.Repeat(InputAction.Down, row).ToArray());
        Press(w, InputAction.Accept);                                                  // what can be done with it
        List<string> actions = Texts(w);
        Assert.Contains("Install", actions);
        Assert.DoesNotContain("Remove", actions);                                      // nothing installed to remove or update
        Assert.DoesNotContain("Check for an update", actions);

        Press(w, InputAction.Accept);                                                  // Install
        List<string> question = Texts(w);
        Assert.Contains("Install RetroArch · Genesis Plus GX?", question);
        Assert.Contains(question, t => t.Contains("will be downloaded from its official source"));

        Press(w, InputAction.Back);                                                    // not now
        Assert.DoesNotContain("Install RetroArch · Genesis Plus GX?", Texts(w));
        Assert.Contains("Sega Genesis · emulators", Texts(w));                         // back on the manager page
        Press(w, InputAction.Back);
        Assert.Contains("Sega Genesis", Texts(w));                                     // and on the platforms page
    });

    [Fact]
    public void A_platforms_controls_are_the_emulators_own_until_Custom_is_chosen_and_Custom_opens_the_controller_screen() => Headless.Run(() =>
    {
        AppSettings settings = Fixture.Services.Settings;
        try
        {
            settings.ControllerModes.Clear();
            MainWindow w = Open();
            Press(w, InputAction.Right, InputAction.Right);                               // Sega Genesis
            Press(w, InputAction.Options);
            List<string> texts = Texts(w);
            Assert.Contains("Controls", texts);
            Assert.Contains("Emulator's own", texts);                                     // the default, shown beside the row

            Press(w, InputAction.Down);                                                   // Resume points, then Controls
            Press(w, InputAction.Accept);
            List<string> menu = Texts(w);
            Assert.Contains("Emulator's own (default)", menu);
            Assert.Contains("Custom", menu);
            Assert.DoesNotContain("Change the controls", menu);                           // only once Custom

            Press(w, InputAction.Down, InputAction.Accept);                               // Custom
            Assert.Equal(RommFrontend.Core.Controllers.ControllerMode.Custom, settings.ControllerModeFor("genesis"));
            Assert.True(w.HasDialogOpen);                                                 // straight into the controller screen
            Press(w, InputAction.Back);

            Press(w, InputAction.Accept);                                                 // back to the menu: now with the way to change
            Assert.Contains("Change the controls", Texts(w));
            Press(w, InputAction.Up, InputAction.Accept);                                 // Emulator's own again
            Assert.Equal(RommFrontend.Core.Controllers.ControllerMode.EmulatorOwn, settings.ControllerModeFor("genesis"));
            Press(w, InputAction.Back);
        }
        finally { settings.ControllerModes.Clear(); }
    });
}
