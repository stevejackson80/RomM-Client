using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class ExtraArgsMenuTests
{
    private static MainWindow Open(int tab)
    {
        var window = new MainWindow(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(tab);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>()
            .Select(t => !string.IsNullOrEmpty(t.Text) ? t.Text : string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? []))   // the keyboard draws its text as runs
            .Where(t => !string.IsNullOrEmpty(t)).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

    [Fact]
    public void The_row_shows_none_or_the_current_arguments()
    {
        Assert.Equal("None", ExtraArgsMenu.Value(""));
        Assert.Equal("-v --x=1", ExtraArgsMenu.Value("-v --x=1"));
        Assert.Equal("Extra arguments for Dolphin", ExtraArgsMenu.Title("Dolphin"));
    }

    [Fact]
    public void A_platforms_options_offer_extra_arguments_for_its_emulator_and_open_the_keyboard_with_the_current_ones() => Headless.Run(() =>
    {
        var emulator = Core.Emulators.EmulatorCatalog.ForPlatform("genesis", Settings.EmulatorOverrides)!;   // the platform the fixture selects first
        try
        {
            Settings.SetExtraArgs(emulator.Id, "--verbose");
            var w = Open(1);                                       // the platforms page
            Press(w, InputAction.Options);
            var menu = Texts(w);
            Assert.Contains("Extra arguments", menu);
            Assert.Contains("--verbose", menu);                     // the current value is shown beside the row

            Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);   // Extra arguments
            var keyboard = Texts(w);
            Assert.Contains($"Extra arguments for {emulator.Name}", keyboard);
            Assert.Contains(keyboard, t => t.Contains("--verbose"));   // and the keyboard starts with it (the text may carry a cursor)
        }
        finally { Settings.SetExtraArgs(emulator.Id, null); }
    });
}
