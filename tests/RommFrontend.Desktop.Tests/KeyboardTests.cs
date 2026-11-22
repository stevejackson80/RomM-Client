using Avalonia.Controls;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for keyboard.</summary>
public sealed class KeyboardTests
{
    private static MainWindow Open(int tab = 0)
    {
        MainWindow window = new(Fixture.Services, new Services.SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(tab);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    [Fact]
    public void The_pad_buttons_type_space_backspace_and_finish() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.SetDevice(InputSource.Xbox);
        Task<KeyboardResult> done = w.ShowKeyboardAsync(new KeyboardOptions { Title = "Test", Initial = "ab" });
        Settle();
        Assert.True(w.HasDialogOpen);

        w.OnAction(InputAction.Accept);    // the highlighted key starts on "t"
        w.OnAction(InputAction.Options);   // space
        w.OnAction(InputAction.Accept);    // another "t"
        w.OnAction(InputAction.Search);    // backspace removes it
        w.OnAction(InputAction.Menu);      // done
        Settle();

        Assert.True(done.IsCompleted);
        Assert.Equal("abt ", done.Result.Text);
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void Back_closes_the_keyboard_but_keeps_what_was_typed() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task<KeyboardResult> done = w.ShowKeyboardAsync(new KeyboardOptions { Initial = "keep" });
        w.OnAction(InputAction.Back);
        Settle();
        Assert.Equal("keep", done.Result.Text);
    });

    [Fact]
    public void A_masked_keyboard_shows_dots_not_the_secret() => Headless.Run(() =>
    {
        MainWindow w = Open();
        _ = w.ShowKeyboardAsync(new KeyboardOptions { Initial = "hunter2", Masked = true });
        Settle();
        List<string> texts = w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Inlines is { Count: > 0 } ? string.Concat(t.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text ?? "").ToList();
        Assert.Contains(texts, t => t.Contains("●●●●●●●"));
        Assert.DoesNotContain(texts, t => t.Contains("hunter2"));
        w.OnAction(InputAction.Back);
    });

    [Fact]
    public void A_physical_keyboard_types_into_the_open_keyboard() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task<KeyboardResult> done = w.ShowKeyboardAsync(new KeyboardOptions { Initial = "" });
        Settle();
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText("zelda\n");     // control characters are ignored
        keyboard.Backspace();
        w.OnAction(InputAction.Menu);
        Assert.Equal("zeld", done.Result.Text);
    });

    [Fact]
    public void On_a_controller_the_search_button_opens_the_keyboard_and_filters_the_list_live() => Headless.Run(() =>
    {
        MainWindow w = Open(3);
        w.SetDevice(InputSource.PlayStation);
        w.OnAction(InputAction.Search);
        Settle();
        Assert.True(w.HasDialogOpen);

        GamesView page = (GamesView)w.FindControl<ContentControl>("ViewHost")!.Content!;
        ListBox list = page.GetVisualDescendants().OfType<ListBox>().First(l => l.ItemCount == 10);
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText("mario");
        Settle();
        Assert.Equal(1, list.ItemCount);                   // the list behind follows what is typed

        w.OnAction(InputAction.Menu);                      // done
        Settle();
        Assert.False(w.HasDialogOpen);
        Assert.Equal(1, list.ItemCount);
    });

    [Fact]
    public void With_a_keyboard_and_mouse_the_search_button_just_focuses_the_box() => Headless.Run(() =>
    {
        MainWindow w = Open(3);
        w.SetDevice(InputSource.KeyboardMouse);
        w.OnAction(InputAction.Search);
        Settle();
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void Enter_on_a_suggestion_jumps_to_that_game_in_the_full_list() => Headless.Run(() =>
    {
        MainWindow w = Open(3);
        GamesView page = (GamesView)w.FindControl<ContentControl>("ViewHost")!.Content!;
        TextBox box = page.GetVisualDescendants().OfType<TextBox>().First();
        box.Focus();
        Settle();
        box.Text = "chrono";
        Settle();
        w.OnAction(InputAction.Accept);
        Settle();

        ListBox list = page.GetVisualDescendants().OfType<ListBox>().First(l => l.ItemCount == 10);
        Assert.Equal("Chrono Trigger", ((GameItem)list.SelectedItem!).Title);   // selected in the full, unfiltered list
        Assert.Equal("", box.Text);
    });
}
