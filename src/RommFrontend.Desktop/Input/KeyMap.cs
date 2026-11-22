using Avalonia.Input;
using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Input;

/// <summary>Turns key presses into the same actions a controller produces.</summary>
internal static class KeyMap
{
    /// <param name="inText">a text box has the keyboard, so letters, Space and the side arrows belong to it</param>
    /// <param name="typing">text is being typed somewhere (a text box, or the on-screen keyboard)</param>
    public static InputAction? Map(KeyEventArgs e, bool inText, bool typing)
    {
        bool ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0;
        bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        return e.Key switch
        {
            Key.Up => InputAction.Up,
            Key.Down => InputAction.Down,
            Key.Left when !inText => InputAction.Left,
            Key.Right when !inText => InputAction.Right,
            Key.Enter => InputAction.Accept,
            Key.Space when !typing => InputAction.Accept,
            Key.Escape => InputAction.Back,
            Key.Back when !typing => InputAction.Back,
            Key.Tab when ctrl => shift ? InputAction.PageLeft : InputAction.PageRight,   // Ctrl+Tab / Ctrl+Shift+Tab change page
            Key.PageUp => InputAction.PageLeft,
            Key.PageDown => InputAction.PageRight,
            Key.F3 => InputAction.Search,
            Key.OemQuestion when !typing => InputAction.Search,   // '/'
            Key.F4 => InputAction.Options,
            Key.F10 => InputAction.Menu,
            Key.F6 => InputAction.Soundtrack,
            _ => null,
        };
    }
}
