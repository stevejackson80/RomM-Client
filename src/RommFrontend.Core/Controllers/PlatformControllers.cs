using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Controllers;

/// <summary>One control on a platform's own controller, and the control on a gamepad it is on unless the player chooses another.</summary>
/// <param name="Id">Stable name used when storing the choice. For RetroArch platforms it is the RetroPad control the core reads.</param>
/// <param name="Label">What the platform's controller calls it ("A", "Cross", "C-Up").</param>
/// <param name="Default">The gamepad control used with no choice made: a best guess at where it sits on the pad.</param>
public sealed record ControllerSlot(string Id, string Label, PadControl Default);

/// <summary>A platform's controller: what it has on it, in the order the screen lists it.</summary>
public sealed record PlatformController(string Name, IReadOnlyList<ControllerSlot> Slots)
{
    public ControllerSlot? Find(string id) => Slots.FirstOrDefault(s => s.Id == id);
}

/// <summary>
/// The controllers of the platforms the app can set a pad up for. A platform not listed here has the generic RetroPad (RetroArch's
/// own layout, which every core reads), so every platform can be set up even before it has a controller of its own.
/// </summary>
public static class PlatformControllers
{
    private static ControllerSlot S(string id, string label, PadControl def) => new(id, label, def);

    private static IEnumerable<ControllerSlot> Dpad() =>
    [
        S("up", "D-pad up", PadControl.DPadUp), S("down", "D-pad down", PadControl.DPadDown),
        S("left", "D-pad left", PadControl.DPadLeft), S("right", "D-pad right", PadControl.DPadRight),
    ];

    private static IEnumerable<ControllerSlot> LeftStick(string prefix) =>
    [
        S("ls_up", prefix + "up", PadControl.LeftStickUp), S("ls_down", prefix + "down", PadControl.LeftStickDown),
        S("ls_left", prefix + "left", PadControl.LeftStickLeft), S("ls_right", prefix + "right", PadControl.LeftStickRight),
    ];

    private static IEnumerable<ControllerSlot> RightStick(string prefix) =>
    [
        S("rs_up", prefix + "up", PadControl.RightStickUp), S("rs_down", prefix + "down", PadControl.RightStickDown),
        S("rs_left", prefix + "left", PadControl.RightStickLeft), S("rs_right", prefix + "right", PadControl.RightStickRight),
    ];

    private static PlatformController Make(string name, params IEnumerable<ControllerSlot>[] groups) => new(name, groups.SelectMany(g => g).ToArray());

    private static ControllerSlot Select => S("select", "Select", PadControl.Back);
    private static ControllerSlot Start => S("start", "Start", PadControl.Start);

    /// <summary>Every control of RetroArch's own pad: used for any platform with no controller of its own below.</summary>
    public static readonly PlatformController RetroPad = Make("Generic controller",
        [S("b", "B", PadControl.South), S("a", "A", PadControl.East), S("y", "Y", PadControl.West), S("x", "X", PadControl.North),
         S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), S("l2", "L2", PadControl.LeftTrigger), S("r2", "R2", PadControl.RightTrigger),
         S("l3", "L3", PadControl.LeftStick), S("r3", "R3", PadControl.RightStick), Select, Start],
        Dpad(), LeftStick("Left stick "), RightStick("Right stick "));

    private static PlatformController PlayStation(string name) => Make(name,
        [S("cross", "Cross", PadControl.South), S("circle", "Circle", PadControl.East), S("square", "Square", PadControl.West), S("triangle", "Triangle", PadControl.North),
         S("l1", "L1", PadControl.LeftShoulder), S("r1", "R1", PadControl.RightShoulder), S("l2", "L2", PadControl.LeftTrigger), S("r2", "R2", PadControl.RightTrigger),
         S("l3", "L3", PadControl.LeftStick), S("r3", "R3", PadControl.RightStick), Select, Start,
         S("analog", "Analog / PS button", PadControl.Guide)],
        Dpad(), LeftStick("Left stick "), RightStick("Right stick "));

    private static readonly Dictionary<string, PlatformController> ByPlatform = new()
    {
        ["nes"] = Make("NES controller", [S("a", "A", PadControl.East), S("b", "B", PadControl.South), Select, Start], Dpad()),
        ["snes"] = Make("SNES controller",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("x", "X", PadControl.North), S("y", "Y", PadControl.West),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Select, Start], Dpad()),
        ["gb"] = Make("Game Boy", [S("a", "A", PadControl.East), S("b", "B", PadControl.South), Select, Start], Dpad()),
        ["gbc"] = Make("Game Boy Color", [S("a", "A", PadControl.East), S("b", "B", PadControl.South), Select, Start], Dpad()),
        ["gba"] = Make("Game Boy Advance",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Select, Start], Dpad()),
        // Mupen64Plus-Next: A and B are RetroPad B and Y, Z is L2, and the C buttons are the right stick.
        ["n64"] = Make("Nintendo 64 controller",
            [S("b", "A", PadControl.South), S("y", "B", PadControl.West), S("l2", "Z", PadControl.LeftTrigger),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Start],
            Dpad(), LeftStick("Control stick "), RightStick("C buttons ")),
        // Genesis Plus GX: A, B and C are RetroPad Y, B and A; X, Y and Z are L, X and R; Mode is Select.
        ["genesis"] = Make("Mega Drive / Genesis 6-button pad",
            [S("y", "A", PadControl.West), S("b", "B", PadControl.South), S("a", "C", PadControl.East),
             S("l", "X", PadControl.LeftShoulder), S("x", "Y", PadControl.North), S("r", "Z", PadControl.RightShoulder),
             S("select", "Mode", PadControl.Back), Start], Dpad()),
        ["psx"] = PlayStation("PlayStation controller (DualShock)"),
        ["ps2"] = PlayStation("PlayStation 2 controller (DualShock 2)"),
        ["ps3"] = PlayStation("PlayStation 3 controller (DualShock 3)"),
    };

    /// <summary>The controller of a platform (the generic RetroPad when it has none of its own).</summary>
    public static PlatformController For(string platformSlug) =>
        ByPlatform.TryGetValue(PlatformCatalog.Canonical(platformSlug), out var c) ? c : RetroPad;

    /// <summary>True if the platform has a controller of its own rather than the generic one.</summary>
    public static bool HasOwn(string platformSlug) => ByPlatform.ContainsKey(PlatformCatalog.Canonical(platformSlug));

    /// <summary>
    /// The RetroPad control a slot of a platform's controller is, for RetroArch. Slots on the retro platforms are named after the
    /// RetroPad control already; the PlayStation controllers' are translated.
    /// </summary>
    public static string RetroPadKey(string slotId) => slotId switch
    {
        "cross" => "b", "circle" => "a", "square" => "y", "triangle" => "x",
        "l1" => "l", "r1" => "r", "analog" => "menu_toggle",
        _ => slotId,
    };

    /// <summary>RetroArch's key stem for a RetroPad control: "b" is <c>input_b_btn</c>, "ls_up" is <c>input_l_y_minus_axis</c>. Null for one it has none for.</summary>
    public static string? RetroArchStem(string retroPadKey) => retroPadKey switch
    {
        "ls_up" => "l_y_minus", "ls_down" => "l_y_plus", "ls_left" => "l_x_minus", "ls_right" => "l_x_plus",
        "rs_up" => "r_y_minus", "rs_down" => "r_y_plus", "rs_left" => "r_x_minus", "rs_right" => "r_x_plus",
        "up" or "down" or "left" or "right" or "b" or "a" or "y" or "x" or "l" or "r" or "l2" or "r2" or "l3" or "r3" or "select" or "start" or "menu_toggle" => retroPadKey,
        _ => null,
    };
}
