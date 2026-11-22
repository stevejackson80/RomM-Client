using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for pointer.</summary>
public sealed class PointerTests
{
    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    // ------------------------------------------------------------------ the pointer is never shown while a controller is in use

    [Fact]
    public void The_pointer_is_hidden_everywhere_while_a_controller_is_in_use_and_comes_back_with_the_mouse() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.ShowTab(MainWindow.SettingsTab);
        Settle();
        List<Border> rows = w.GetVisualDescendants().OfType<ActionsPage>().Single().GetVisualDescendants().OfType<Border>().Where(b => b.Cursor is not null).ToList();
        Assert.NotEmpty(rows);

        w.SetDevice(InputSource.Xbox);
        Settle();
        Assert.Same(UiCursor.Hidden, w.Cursor);                              // the window itself
        Assert.All(rows, r => Assert.Same(UiCursor.Hidden, r.Cursor));       // and the clickable rows that used to show a hand
        Assert.True(UiCursor.PadInUse);

        w.SetDevice(InputSource.KeyboardMouse);
        Settle();
        Assert.Null(w.Cursor);                                               // the normal pointer again
        Assert.All(rows, r => { Assert.NotNull(r.Cursor); Assert.NotSame(UiCursor.Hidden, r.Cursor); });
        w.OnAction(InputAction.Back); Settle();
    });

    [Fact]
    public void Dialogs_opened_while_a_controller_is_in_use_never_show_a_pointer_either() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.SetDevice(InputSource.PlayStation);
        w.ShowTab(MainWindow.SettingsTab);
        Settle();
        List<Border> rows = w.GetVisualDescendants().OfType<ActionsPage>().Single().GetVisualDescendants().OfType<Border>().Where(b => b.Cursor is not null).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Same(UiCursor.Hidden, r.Cursor));
        w.OnAction(InputAction.Back); Settle();
    });

    [Fact]
    public void Moving_the_mouse_switches_back_to_it_but_a_pixel_of_jitter_does_not() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.MouseMove(new Point(400, 400)); Settle();
        Assert.Equal(InputSource.KeyboardMouse, w.ActiveDevice);

        w.SetDevice(InputSource.Xbox);
        w.MouseMove(new Point(401, 400)); Settle();                           // a resting hand
        Assert.Equal(InputSource.Xbox, w.ActiveDevice);
        Assert.Same(UiCursor.Hidden, w.Cursor);

        w.MouseMove(new Point(600, 500)); Settle();                           // a real move
        Assert.Equal(InputSource.KeyboardMouse, w.ActiveDevice);
        Assert.Null(w.Cursor);
    });

    // ------------------------------------------------------------------ the highlight belongs to the controller

    [Fact]
    public void A_button_under_a_resting_pointer_still_shows_the_controllers_highlight() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task<int> task = w.ChoiceAsync("Title", "Message", ["One", "Two", "Three"]);
        Settle();
        List<Button> buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Content is "One" or "Two" or "Three").ToList();
        Assert.Equal(3, buttons.Count);

        void AssertHighlighted(int index)
        {
            for (int i = 0; i < 3; i++)
            {
                IBrush expected = i == index ? Palette.Accent : Palette.PanelHi;
                Assert.Same(expected, buttons[i].Background);
                // the colours the theme would use for a hovered or pressed button are the same, so a pointer on it changes nothing
                Assert.Same(expected, buttons[i].Resources["ButtonBackgroundPointerOver"]);
                Assert.Same(expected, buttons[i].Resources["ButtonBackgroundPressed"]);
            }
        }
        AssertHighlighted(0);
        w.OnAction(InputAction.Right); Settle();
        AssertHighlighted(1);
        w.OnAction(InputAction.Right); Settle();
        AssertHighlighted(2);
        w.OnAction(InputAction.Left); Settle();
        AssertHighlighted(1);
        w.OnAction(InputAction.Back); Settle();
        Assert.Equal(-1, task.Result);
    });

    [Fact]
    public void The_highlight_follows_the_mouse_when_it_moves_over_a_button() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task<int> task = w.ChoiceAsync("Title", "Message", ["One", "Two", "Three"]);
        Settle();
        Button three = w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Three"));
        Point centre = three.TranslatePoint(new Point(three.Bounds.Width / 2, three.Bounds.Height / 2), w)!.Value;
        w.MouseMove(centre.WithX(centre.X - 5)); w.MouseMove(centre); Settle();
        Assert.Same(Palette.Accent, three.Background);                        // real movement highlights it
        w.OnAction(InputAction.Left); Settle();
        Assert.NotSame(Palette.Accent, three.Background);                     // and the controller moves it on again
        w.OnAction(InputAction.Back); Settle();
    });

    [Fact]
    public void The_update_notes_dialog_buttons_keep_the_controllers_highlight_under_a_resting_pointer() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task<int> task = w.ShowNotesChoiceAsync("Update available", "Version 9.9.9 is available.", [new(RommFrontend.Core.Updates.NoteKind.Paragraph, "Some notes.")], ["One", "Two", "Three"]);
        Settle();
        List<Button> buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Content is "One" or "Two" or "Three").ToList();
        Assert.Equal(3, buttons.Count);

        void AssertHighlighted(int index)
        {
            for (int i = 0; i < 3; i++)
            {
                IBrush expected = i == index ? Palette.Accent : Palette.PanelHi;
                Assert.Same(expected, buttons[i].Background);
                Assert.Same(expected, buttons[i].Resources["ButtonBackgroundPointerOver"]);   // a pointer on it changes nothing
            }
        }
        AssertHighlighted(0);
        w.OnAction(InputAction.Right); Settle();
        AssertHighlighted(1);
        w.OnAction(InputAction.Left); Settle();
        AssertHighlighted(0);
        w.OnAction(InputAction.Back); Settle();
        Assert.Equal(-1, task.Result);
    });
}
