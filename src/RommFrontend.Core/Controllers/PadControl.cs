namespace RommFrontend.Core.Controllers;

/// <summary>
/// A physical control on a gamepad, named by where it is rather than what is printed on it (SDL's gamepad layout, which every
/// pad SDL recognises is translated to: south is Xbox A, PlayStation Cross, Switch B).
/// </summary>
public enum PadControl
{
    South, East, West, North,
    Back, Guide, Start,
    LeftStick, RightStick,
    LeftShoulder, RightShoulder,
    DPadUp, DPadDown, DPadLeft, DPadRight,
    LeftTrigger, RightTrigger,
    LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
    RightStickUp, RightStickDown, RightStickLeft, RightStickRight,
}

/// <summary>What each <see cref="PadControl"/> is called and how the emulators this app configures write it.</summary>
public static class PadControls
{
    public static readonly IReadOnlyList<PadControl> All = Enum.GetValues<PadControl>();

    /// <summary>The controls that are a direction of a stick or a trigger (read as an axis) rather than a button.</summary>
    public static bool IsAxis(this PadControl c) => c is >= PadControl.LeftTrigger;

    /// <summary>The controls that are one direction of a stick.</summary>
    public static bool IsStickDirection(this PadControl c) => c is >= PadControl.LeftStickUp;

    public static string Label(this PadControl c) => c switch
    {
        PadControl.South => "Bottom button",
        PadControl.East => "Right button",
        PadControl.West => "Left button",
        PadControl.North => "Top button",
        PadControl.Back => "Back / Select",
        PadControl.Guide => "Home / Guide",
        PadControl.Start => "Start",
        PadControl.LeftStick => "Left stick click",
        PadControl.RightStick => "Right stick click",
        PadControl.LeftShoulder => "Left bumper",
        PadControl.RightShoulder => "Right bumper",
        PadControl.DPadUp => "D-pad up",
        PadControl.DPadDown => "D-pad down",
        PadControl.DPadLeft => "D-pad left",
        PadControl.DPadRight => "D-pad right",
        PadControl.LeftTrigger => "Left trigger",
        PadControl.RightTrigger => "Right trigger",
        PadControl.LeftStickUp => "Left stick up",
        PadControl.LeftStickDown => "Left stick down",
        PadControl.LeftStickLeft => "Left stick left",
        PadControl.LeftStickRight => "Left stick right",
        PadControl.RightStickUp => "Right stick up",
        PadControl.RightStickDown => "Right stick down",
        PadControl.RightStickLeft => "Right stick left",
        PadControl.RightStickRight => "Right stick right",
        _ => c.ToString(),
    };

    /// <summary>
    /// A few characters to write on the platform's controller to say which control of the pad it uses: Btm, Rgt, Lft and Top are the
    /// pad's bottom, right, left and top buttons (named by where they are, because what is printed on them differs from pad to pad).
    /// </summary>
    public static string Caption(this PadControl c) => c switch
    {
        PadControl.South => "Btm", PadControl.East => "Rgt", PadControl.West => "Lft", PadControl.North => "Top",
        PadControl.Back => "Back", PadControl.Guide => "Home", PadControl.Start => "Start",
        PadControl.LeftStick => "L3", PadControl.RightStick => "R3",
        PadControl.LeftShoulder => "LB", PadControl.RightShoulder => "RB",
        PadControl.LeftTrigger => "LT", PadControl.RightTrigger => "RT",
        PadControl.DPadUp => "D↑", PadControl.DPadDown => "D↓", PadControl.DPadLeft => "D←", PadControl.DPadRight => "D→",
        PadControl.LeftStickUp => "L↑", PadControl.LeftStickDown => "L↓", PadControl.LeftStickLeft => "L←", PadControl.LeftStickRight => "L→",
        PadControl.RightStickUp => "R↑", PadControl.RightStickDown => "R↓", PadControl.RightStickLeft => "R←", PadControl.RightStickRight => "R→",
        _ => c.Label(),
    };

    // ------------------------------------------------------------------ RetroArch (SDL3 driver: SDL's gamepad button and axis numbers)

    /// <summary>The key suffix ("btn" or "axis") and value RetroArch's controller profile uses, e.g. ("btn", "0") or ("axis", "+4").</summary>
    public static (string Kind, string Value) RetroArch(this PadControl c) => c switch
    {
        PadControl.South => ("btn", "0"), PadControl.East => ("btn", "1"), PadControl.West => ("btn", "2"), PadControl.North => ("btn", "3"),
        PadControl.Back => ("btn", "4"), PadControl.Guide => ("btn", "5"), PadControl.Start => ("btn", "6"),
        PadControl.LeftStick => ("btn", "7"), PadControl.RightStick => ("btn", "8"),
        PadControl.LeftShoulder => ("btn", "9"), PadControl.RightShoulder => ("btn", "10"),
        PadControl.DPadUp => ("btn", "11"), PadControl.DPadDown => ("btn", "12"), PadControl.DPadLeft => ("btn", "13"), PadControl.DPadRight => ("btn", "14"),
        PadControl.LeftTrigger => ("axis", "+4"), PadControl.RightTrigger => ("axis", "+5"),
        PadControl.LeftStickUp => ("axis", "-1"), PadControl.LeftStickDown => ("axis", "+1"),
        PadControl.LeftStickLeft => ("axis", "-0"), PadControl.LeftStickRight => ("axis", "+0"),
        PadControl.RightStickUp => ("axis", "-3"), PadControl.RightStickDown => ("axis", "+3"),
        PadControl.RightStickLeft => ("axis", "-2"), PadControl.RightStickRight => ("axis", "+2"),
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    // ------------------------------------------------------------------ DuckStation (SDL names, {0} is the pad number)

    public static string DuckStation(this PadControl c) => c switch
    {
        PadControl.South => "A", PadControl.East => "B", PadControl.West => "X", PadControl.North => "Y",
        PadControl.Back => "Back", PadControl.Guide => "Guide", PadControl.Start => "Start",
        PadControl.LeftStick => "LeftStick", PadControl.RightStick => "RightStick",
        PadControl.LeftShoulder => "LeftShoulder", PadControl.RightShoulder => "RightShoulder",
        PadControl.DPadUp => "DPadUp", PadControl.DPadDown => "DPadDown", PadControl.DPadLeft => "DPadLeft", PadControl.DPadRight => "DPadRight",
        PadControl.LeftTrigger => "+LeftTrigger", PadControl.RightTrigger => "+RightTrigger",
        PadControl.LeftStickUp => "-LeftY", PadControl.LeftStickDown => "+LeftY", PadControl.LeftStickLeft => "-LeftX", PadControl.LeftStickRight => "+LeftX",
        PadControl.RightStickUp => "-RightY", PadControl.RightStickDown => "+RightY", PadControl.RightStickLeft => "-RightX", PadControl.RightStickRight => "+RightX",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    // ------------------------------------------------------------------ RPCS3 (SDL pad handler names)

    public static string Rpcs3(this PadControl c) => c switch
    {
        PadControl.South => "South", PadControl.East => "East", PadControl.West => "West", PadControl.North => "North",
        PadControl.Back => "Back", PadControl.Guide => "Guide", PadControl.Start => "Start",
        PadControl.LeftStick => "LS", PadControl.RightStick => "RS",
        PadControl.LeftShoulder => "LB", PadControl.RightShoulder => "RB",
        PadControl.DPadUp => "Up", PadControl.DPadDown => "Down", PadControl.DPadLeft => "Left", PadControl.DPadRight => "Right",
        PadControl.LeftTrigger => "LT", PadControl.RightTrigger => "RT",
        PadControl.LeftStickUp => "LS Y+", PadControl.LeftStickDown => "LS Y-", PadControl.LeftStickLeft => "LS X-", PadControl.LeftStickRight => "LS X+",
        PadControl.RightStickUp => "RS Y+", PadControl.RightStickDown => "RS Y-", PadControl.RightStickLeft => "RS X-", PadControl.RightStickRight => "RS X+",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    // ------------------------------------------------------------------ SDL's own numbers

    /// <summary>SDL's gamepad button number, or null for a trigger or a stick direction (read as an axis).</summary>
    public static int? SdlButton(this PadControl c) => c.IsAxis() ? null : (int)c;

    /// <summary>SDL's gamepad axis number and the direction that counts as pressed (+1 or -1), or null for a button.</summary>
    public static (int Axis, int Sign)? SdlAxis(this PadControl c) => c switch
    {
        PadControl.LeftTrigger => (4, 1), PadControl.RightTrigger => (5, 1),
        PadControl.LeftStickUp => (1, -1), PadControl.LeftStickDown => (1, 1), PadControl.LeftStickLeft => (0, -1), PadControl.LeftStickRight => (0, 1),
        PadControl.RightStickUp => (3, -1), PadControl.RightStickDown => (3, 1), PadControl.RightStickLeft => (2, -1), PadControl.RightStickRight => (2, 1),
        _ => null,
    };

    // ------------------------------------------------------------------ Dolphin (the names it gives a pad's controls, the same for XInput and SDL)

    public static string Dolphin(this PadControl c) => c switch
    {
        PadControl.South => "`Button A`", PadControl.East => "`Button B`", PadControl.West => "`Button X`", PadControl.North => "`Button Y`",
        PadControl.Back => "`Back`", PadControl.Guide => "`Guide`", PadControl.Start => "`Start`",
        PadControl.LeftStick => "`Thumb L`", PadControl.RightStick => "`Thumb R`",
        PadControl.LeftShoulder => "`Shoulder L`", PadControl.RightShoulder => "`Shoulder R`",
        PadControl.DPadUp => "`Pad N`", PadControl.DPadDown => "`Pad S`", PadControl.DPadLeft => "`Pad W`", PadControl.DPadRight => "`Pad E`",
        PadControl.LeftTrigger => "`Trigger L`", PadControl.RightTrigger => "`Trigger R`",
        PadControl.LeftStickUp => "`Left Y+`", PadControl.LeftStickDown => "`Left Y-`", PadControl.LeftStickLeft => "`Left X-`", PadControl.LeftStickRight => "`Left X+`",
        PadControl.RightStickUp => "`Right Y+`", PadControl.RightStickDown => "`Right Y-`", PadControl.RightStickLeft => "`Right X-`", PadControl.RightStickRight => "`Right X+`",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };
}
