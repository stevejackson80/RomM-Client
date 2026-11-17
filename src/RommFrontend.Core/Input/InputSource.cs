namespace RommFrontend.Core.Input;

/// <summary>Which kind of input the player is currently using; drives which button names/icons we show.</summary>
public enum InputSource { KeyboardMouse, Xbox, PlayStation, Nintendo }

/// <summary>Logical controls the UI refers to in its hint bar, independent of the physical device.</summary>
public enum Glyph { Move, Confirm, Back, Search, Options, PageLeft, PageRight, Menu, Soundtrack }

/// <summary>Names the physical button behind a <see cref="Glyph"/> for each device family.</summary>
public static class ButtonLabels
{
    /// <summary>Human-readable name for use in sentences and button captions ("Cross", "A", "Enter", "D-pad").</summary>
    public static string Name(InputSource device, Glyph glyph) =>
        glyph == Glyph.Move ? (device == InputSource.KeyboardMouse ? "Arrow keys" : "D-pad") : Printed(Token(device, glyph));

    /// <summary>The token as printed on the button or written in a sentence: a Nintendo pad's NA token is the button marked A.</summary>
    private static string Printed(string token) => token switch
    {
        "NA" => "A", "NB" => "B", "NX" => "X", "NY" => "Y", "Plus" => "+", "Minus" => "−",
        _ => token,
    };

    /// <summary>
    /// Stable token for the button: "A", "Cross", "Enter"... The UI turns tokens into icons or keycaps.
    /// Must stay in sync with the bindings in InputRouter / SonyPadMapper.
    /// </summary>
    public static string Token(InputSource device, Glyph glyph) => (device, glyph) switch
    {
        (InputSource.Xbox, Glyph.Confirm) => "A",
        (InputSource.Xbox, Glyph.Back) => "B",
        (InputSource.Xbox, Glyph.Search) => "X",
        (InputSource.Xbox, Glyph.Options) => "Y",
        (InputSource.Xbox, Glyph.PageLeft) => "LB",
        (InputSource.Xbox, Glyph.PageRight) => "RB",
        (InputSource.Xbox, Glyph.Menu) => "Menu",
        (InputSource.Xbox, Glyph.Soundtrack) => "RT",
        (InputSource.Xbox, Glyph.Move) => "DPad",

        (InputSource.PlayStation, Glyph.Confirm) => "Cross",
        (InputSource.PlayStation, Glyph.Back) => "Circle",
        (InputSource.PlayStation, Glyph.Search) => "Square",
        (InputSource.PlayStation, Glyph.Options) => "Triangle",
        (InputSource.PlayStation, Glyph.PageLeft) => "L1",
        (InputSource.PlayStation, Glyph.PageRight) => "R1",
        (InputSource.PlayStation, Glyph.Menu) => "Options",
        (InputSource.PlayStation, Glyph.Soundtrack) => "R2",
        (InputSource.PlayStation, Glyph.Move) => "DPad",

        // Nintendo pads: the controls are by position (confirm is the bottom button), and what is printed on them is different
        (InputSource.Nintendo, Glyph.Confirm) => "NB",
        (InputSource.Nintendo, Glyph.Back) => "NA",
        (InputSource.Nintendo, Glyph.Search) => "NY",
        (InputSource.Nintendo, Glyph.Options) => "NX",
        (InputSource.Nintendo, Glyph.PageLeft) => "L",
        (InputSource.Nintendo, Glyph.PageRight) => "R",
        (InputSource.Nintendo, Glyph.Menu) => "Plus",
        (InputSource.Nintendo, Glyph.Soundtrack) => "ZR",
        (InputSource.Nintendo, Glyph.Move) => "DPad",

        (_, Glyph.Confirm) => "Enter",
        (_, Glyph.Back) => "Esc",
        (_, Glyph.Search) => "F3",
        (_, Glyph.Options) => "F4",
        (_, Glyph.PageLeft) => "PgUp",
        (_, Glyph.PageRight) => "PgDn",
        (_, Glyph.Menu) => "F10",
        (_, Glyph.Soundtrack) => "F6",
        (_, Glyph.Move) => "Arrows",
        _ => glyph.ToString(),
    };
}
