using Avalonia.Controls;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for keyboard symbol.</summary>
public sealed class KeyboardSymbolTests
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
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static List<string> Texts(MainWindow w) =>
        w.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    /// <summary>Opens the keyboard on a pad (so the highlighted key starts on "t") and goes to the symbol row, on the "=" key.</summary>
    private static (MainWindow Window, Task<KeyboardResult> Result) OpenAtSymbols()
    {
        MainWindow w = Open();
        w.SetDevice(InputSource.Xbox);
        Task<KeyboardResult> result = w.ShowKeyboardAsync(new KeyboardOptions { Title = "Test", Initial = "" });
        Settle();
        Press(w, InputAction.Down, InputAction.Down, InputAction.Down);      // the symbol row
        Press(w, InputAction.Right, InputAction.Right, InputAction.Right);   // ... "=" is the eighth key; the quote is the ninth
        return (w, result);
    }

    [Fact]
    public void The_symbol_row_has_a_quote_and_a_backslash() => Headless.Run(() =>
    {
        (MainWindow? w, Task<KeyboardResult> _) = OpenAtSymbols();
        List<string> keys = Texts(w);
        Assert.Contains("\"", keys);
        Assert.Contains("\\", keys);
        Assert.Contains("=", keys);
        Assert.DoesNotContain("(", keys);     // the parentheses are on Shift now
        Assert.DoesNotContain(")", keys);
    });

    [Fact]
    public void The_quote_and_the_backslash_type_what_they_show() => Headless.Run(() =>
    {
        (MainWindow? w, Task<KeyboardResult>? result) = OpenAtSymbols();
        Press(w, InputAction.Right);                 // the quote
        Press(w, InputAction.Accept);
        Press(w, InputAction.Right, InputAction.Accept);   // the backslash
        Press(w, InputAction.Menu);                   // done
        Assert.Equal("\"\\", result.Result.Text);
    });

    [Fact]
    public void Shift_turns_those_two_keys_into_the_parentheses_so_nothing_that_could_be_typed_before_is_lost() => Headless.Run(() =>
    {
        (MainWindow? w, Task<KeyboardResult>? result) = OpenAtSymbols();
        Press(w, InputAction.PageLeft);               // Shift
        List<string> shifted = Texts(w);
        Assert.Contains("(", shifted);
        Assert.Contains(")", shifted);
        Assert.DoesNotContain("\"", shifted);

        Press(w, InputAction.Right, InputAction.Accept);     // "(" on the quote's key; Shift is used up
        Assert.Contains("\"", Texts(w));                      // back to the unshifted keys
        Press(w, InputAction.PageLeft, InputAction.Right, InputAction.Accept);   // Shift again, then ")" on the backslash's key
        Press(w, InputAction.Menu);
        Assert.Equal("()", result.Result.Text);
    });
}
