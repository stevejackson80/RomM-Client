using RommFrontend.Core.Input;

namespace RommFrontend.Core.Controllers;

/// <summary>
/// What a control of the player's pad is called and drawn as for each family of pad. The controls are named by position (South is the
/// bottom button), but what is printed on them differs: the bottom button is A on an Xbox pad, Cross on a PlayStation pad and B on a
/// Nintendo pad. <see cref="InputSource.Xbox"/>, <see cref="InputSource.PlayStation"/> and <see cref="InputSource.Nintendo"/> are the
/// three styles.
/// </summary>
public static class PadGlyphs
{
    /// <summary>The token <c>HintBar</c> draws as a coloured button for a face button, or null for a control that is not drawn as one.</summary>
    public static string? FaceToken(InputSource style, PadControl control) => (style, control) switch
    {
        (InputSource.PlayStation, PadControl.South) => "Cross",
        (InputSource.PlayStation, PadControl.East) => "Circle",
        (InputSource.PlayStation, PadControl.West) => "Square",
        (InputSource.PlayStation, PadControl.North) => "Triangle",
        (InputSource.Nintendo, PadControl.South) => "NB",
        (InputSource.Nintendo, PadControl.East) => "NA",
        (InputSource.Nintendo, PadControl.West) => "NY",
        (InputSource.Nintendo, PadControl.North) => "NX",
        (_, PadControl.South) => "A",
        (_, PadControl.East) => "B",
        (_, PadControl.West) => "X",
        (_, PadControl.North) => "Y",
        _ => null,
    };

    /// <summary>The name of the control as printed on a pad of this style ("A", "Circle", "ZL"...), or its general name when it is the same everywhere.</summary>
    public static string Name(InputSource style, PadControl control)
    {
        InputSource style3 = style == InputSource.KeyboardMouse ? InputSource.Xbox : style;
        return control switch
        {
            PadControl.South => style3 switch { InputSource.PlayStation => "Cross", InputSource.Nintendo => "B", _ => "A" },
            PadControl.East => style3 switch { InputSource.PlayStation => "Circle", InputSource.Nintendo => "A", _ => "B" },
            PadControl.West => style3 switch { InputSource.PlayStation => "Square", InputSource.Nintendo => "Y", _ => "X" },
            PadControl.North => style3 switch { InputSource.PlayStation => "Triangle", InputSource.Nintendo => "X", _ => "Y" },
            PadControl.Back => style3 switch { InputSource.PlayStation => "Share", InputSource.Nintendo => "Minus", _ => "View" },
            PadControl.Start => style3 switch { InputSource.PlayStation => "Options", InputSource.Nintendo => "Plus", _ => "Menu" },
            PadControl.Guide => style3 switch { InputSource.PlayStation => "PS button", InputSource.Nintendo => "Home", _ => "Guide" },
            PadControl.LeftShoulder => style3 switch { InputSource.PlayStation => "L1", InputSource.Nintendo => "L", _ => "LB" },
            PadControl.RightShoulder => style3 switch { InputSource.PlayStation => "R1", InputSource.Nintendo => "R", _ => "RB" },
            PadControl.LeftTrigger => style3 switch { InputSource.PlayStation => "L2", InputSource.Nintendo => "ZL", _ => "LT" },
            PadControl.RightTrigger => style3 switch { InputSource.PlayStation => "R2", InputSource.Nintendo => "ZR", _ => "RT" },
            _ => control.Label(),
        };
    }

    /// <summary>A few characters to write on a small spot of a drawing for the control.</summary>
    public static string Caption(InputSource style, PadControl control) => control switch
    {
        PadControl.Back when style == InputSource.Nintendo => "−",
        PadControl.Start when style == InputSource.Nintendo => "+",
        PadControl.Start when style == InputSource.PlayStation => "Opt",
        PadControl.Guide when style == InputSource.PlayStation => "PS",
        PadControl.South or PadControl.East or PadControl.West or PadControl.North or PadControl.Back or PadControl.Start or PadControl.Guide
            or PadControl.LeftShoulder or PadControl.RightShoulder or PadControl.LeftTrigger or PadControl.RightTrigger => Name(style, control),
        _ => control.Caption(),
    };

    /// <summary>
    /// The style a pad is drawn in: PlayStation for a PlayStation pad and Nintendo for a Nintendo pad (as SDL says), otherwise whatever
    /// <see cref="PadStyles"/> says from its USB ids and names, otherwise Xbox.
    /// </summary>
    public static InputSource StyleOf(bool playStation, bool nintendoType, int vendorId, int productId, params string[] names)
    {
        if (playStation) return InputSource.PlayStation;
        if (nintendoType) return InputSource.Nintendo;
        return PadStyles.Default.Find(vendorId, productId, names) ?? InputSource.Xbox;
    }
}
