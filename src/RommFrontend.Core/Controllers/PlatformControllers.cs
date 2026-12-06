using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Controllers;

/// <summary>
/// The controllers of the platforms the app can set a pad up for. A platform not listed here has the generic RetroPad (RetroArch's
/// own layout, which every core reads), so every platform can be set up even before it has a controller of its own.
/// </summary>
public static class PlatformControllers
{
    /// <summary>The switch that has Beetle Saturn read the Saturn's 3D Control Pad (with its stick) instead of the digital Control Pad.</summary>
    public const string Saturn3DPadToggle = "analog_pad";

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

    /// <summary>
    /// The Xbox pads. The 360's controller has every control (Xenia can move any of them). The original Xbox's has none that are an
    /// axis (xemu can't move a stick or a trigger, only invert a stick), so those are not listed and the sticks have switches instead.
    /// </summary>
    private static PlatformController Xbox(string name, bool guide) => Make(name,
        [S("xa", "A", PadControl.South), S("xb", "B", PadControl.East), S("xx", "X", PadControl.West), S("xy", "Y", PadControl.North),
         S("lb", guide ? "LB" : "Black", PadControl.LeftShoulder), S("rb", guide ? "RB" : "White", PadControl.RightShoulder)],
        guide ? [S("lt", "LT", PadControl.LeftTrigger), S("rt", "RT", PadControl.RightTrigger)] : [],
        [S("lsc", "Left stick (press)", PadControl.LeftStick), S("rsc", "Right stick (press)", PadControl.RightStick),
         S("back", "Back", PadControl.Back), S("start", "Start", PadControl.Start)],
        guide ? [S("guide", "Xbox button", PadControl.Guide)] : [],
        Dpad(), guide ? LeftStick("Left stick ") : [], guide ? RightStick("Right stick ") : [])
        with
        {
            Toggles = guide ? [] :
            [
                new("invert_left_x", "Invert left stick X"), new("invert_left_y", "Invert left stick Y"),
                new("invert_right_x", "Invert right stick X"), new("invert_right_y", "Invert right stick Y"),
            ],
        };


    // Genesis Plus GX: A, B and C are RetroPad Y, B and A; X, Y and Z are L, X and R; Mode is Select.
    private static PlatformController MegaDrive() => Make("Mega Drive / Genesis 6-button pad",
        [S("y", "A", PadControl.West), S("b", "B", PadControl.South), S("a", "C", PadControl.East),
         S("l", "X", PadControl.LeftShoulder), S("x", "Y", PadControl.North), S("r", "Z", PadControl.RightShoulder),
         S("select", "Mode", PadControl.Back), Start], Dpad());

    // PicoDrive's input list (libretro.c) names RetroPad B "Button 1 Start", A "Button 2" and Start "Button Pause". Genesis Plus GX's
    // two-button pad reads the same B and A (libretro.c, DEVICE_PAD2B); its Pause on Start was not checked in its source.
    private static PlatformController MasterSystem(string name) =>
        Make(name, [S("b", "1", PadControl.South), S("a", "2", PadControl.East), S("start", "Pause", PadControl.Start)], Dpad());

    private static PlatformController PlayStation(string name) => Make(name,
        [S("cross", "Cross", PadControl.South), S("circle", "Circle", PadControl.East), S("square", "Square", PadControl.West), S("triangle", "Triangle", PadControl.North),
         S("l1", "L1", PadControl.LeftShoulder), S("r1", "R1", PadControl.RightShoulder), S("l2", "L2", PadControl.LeftTrigger), S("r2", "R2", PadControl.RightTrigger),
         S("l3", "L3", PadControl.LeftStick), S("r3", "R3", PadControl.RightStick), Select, Start,
         S("analog", "Analog / PS button", PadControl.Guide)],
        Dpad(), LeftStick("Left stick "), RightStick("Right stick "));

    private static PlatformController Joystick() => Make("Joystick", [S("b", "Fire", PadControl.South), S("a", "Second fire", PadControl.East)], Dpad());

    private static readonly Dictionary<string, PlatformController> ByPlatform = new()
    {
        ["nes"] = Make("NES controller", [S("a", "A", PadControl.East), S("b", "B", PadControl.South), Select, Start], Dpad()),
        ["snes"] = Make("SNES controller",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("x", "X", PadControl.North), S("y", "Y", PadControl.West),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Select, Start], Dpad()),
        // Atari's joysticks: one fire button on the 2600 (and the console's Select and Reset switches), two on the 7800.
        ["atari2600"] = Make("Atari 2600 joystick", [S("b", "Fire", PadControl.South), S("select", "Select", PadControl.Back), S("start", "Reset", PadControl.Start)], Dpad()),
        ["atari5200"] = Make("Atari 5200 controller", [S("b", "Fire (left)", PadControl.South), S("a", "Fire (right)", PadControl.East), S("select", "Pause", PadControl.Back), S("start", "Start", PadControl.Start)], Dpad()),
        ["atari7800"] = Make("Atari 7800 joystick", [S("b", "Fire 1", PadControl.South), S("a", "Fire 2", PadControl.East), S("select", "Select", PadControl.Back), S("start", "Pause", PadControl.Start)], Dpad()),
        ["lynx"] = Make("Atari Lynx", [S("b", "B", PadControl.South), S("a", "A", PadControl.East), S("l", "Option 1", PadControl.LeftShoulder), S("r", "Option 2", PadControl.RightShoulder), S("start", "Pause", PadControl.Start)], Dpad()),
        ["tg16"] = Make("PC Engine / TurboGrafx-16 pad", [S("b", "II", PadControl.South), S("a", "I", PadControl.East), S("select", "Select", PadControl.Back), S("start", "Run", PadControl.Start)], Dpad()),
        ["pc-fx"] = Make("PC-FX pad",
            [S("b", "I", PadControl.South), S("a", "II", PadControl.East), S("y", "III", PadControl.West), S("x", "IV", PadControl.North),
             S("l", "V", PadControl.LeftShoulder), S("r", "VI", PadControl.RightShoulder), S("select", "Select", PadControl.Back), S("start", "Run", PadControl.Start)], Dpad()),
        ["neogeo"] = Make("Neo Geo stick", [S("b", "A", PadControl.South), S("a", "B", PadControl.East), S("y", "C", PadControl.West), S("x", "D", PadControl.North), S("select", "Coin", PadControl.Back), S("start", "Start", PadControl.Start)], Dpad()),
        ["arcade"] = Make("Arcade panel",
            [S("b", "Button 1", PadControl.South), S("a", "Button 2", PadControl.East), S("y", "Button 3", PadControl.West), S("x", "Button 4", PadControl.North),
             S("l", "Button 5", PadControl.LeftShoulder), S("r", "Button 6", PadControl.RightShoulder), S("select", "Coin", PadControl.Back), S("start", "Start", PadControl.Start)], Dpad()),
        ["3do"] = Make("3DO controller",
            [S("b", "A", PadControl.South), S("a", "B", PadControl.East), S("y", "C", PadControl.West), S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder),
             S("select", "X (Stop)", PadControl.Back), S("start", "P (Play/Pause)", PadControl.Start)], Dpad()),
        ["virtualboy"] = Make("Virtual Boy controller",
            [S("b", "B", PadControl.South), S("a", "A", PadControl.East), S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Select, Start],
            Dpad(), RightStick("Right pad ")),
        ["ngp"] = Make("Neo Geo Pocket", [S("b", "A", PadControl.South), S("a", "B", PadControl.East), S("start", "Option", PadControl.Start)], Dpad()),
        ["wonderswan"] = Make("WonderSwan",
            [S("b", "B", PadControl.South), S("a", "A", PadControl.East), S("start", "Start", PadControl.Start),
             S("up", "X1 (up)", PadControl.DPadUp), S("right", "X2 (right)", PadControl.DPadRight), S("down", "X3 (down)", PadControl.DPadDown), S("left", "X4 (left)", PadControl.DPadLeft),
             S("rs_up", "Y1 (up)", PadControl.RightStickUp), S("rs_right", "Y2 (right)", PadControl.RightStickRight), S("rs_down", "Y3 (down)", PadControl.RightStickDown), S("rs_left", "Y4 (left)", PadControl.RightStickLeft)]),
        ["colecovision"] = Make("ColecoVision controller", [S("b", "Left button", PadControl.South), S("a", "Right button", PadControl.East)], Dpad()),
        // Beetle Saturn: A, B and C are RetroPad B, A and R; X, Y and Z are Y, X and L; the shoulder buttons are L2 and R2. The 3D Control Pad
        // (the analog one) adds a stick, on the left stick, and a mode switch, on Select (docs.libretro.com/library/beetle_saturn and the core's
        // input.c: input_map_3d_pad and input_map_3d_pad_mode_switch). The stick and the switch only do something when the 3D pad is turned
        // on below; Beetle Saturn starts with the digital Control Pad.
        ["saturn"] = Make("Saturn 3D Control Pad",
            [S("b", "A", PadControl.South), S("a", "B", PadControl.East), S("r", "C", PadControl.RightShoulder),
             S("y", "X", PadControl.West), S("x", "Y", PadControl.North), S("l", "Z", PadControl.LeftShoulder),
             S("l2", "L", PadControl.LeftTrigger), S("r2", "R", PadControl.RightTrigger), Start,
             S("select", "Mode switch (3D pad only)", PadControl.Back)],
            Dpad(), LeftStick("Analog stick (3D pad only) "))
            with
            {
                Toggles = [new(Saturn3DPadToggle, "Use the 3D Control Pad (Beetle Saturn only)")],
            },
        // The home computers read a joystick: a fire button (and a second one on the Amiga's and some others).
        ["c64"] = Joystick(), ["c128"] = Joystick(), ["c-plus-4"] = Joystick(), ["vic-20"] = Joystick(),
        ["zxs"] = Joystick(), ["acpc"] = Joystick(), ["amiga"] = Joystick(),
        // PUAE reads the CD32's own pad for CD32 games: Red is RetroPad B, Blue A, Green Y and Yellow X; Play is Start, Rewind and Forward are L and R.
        ["amiga-cd32"] = Make("Amiga CD32 pad",
            [S("b", "Red", PadControl.South), S("a", "Blue", PadControl.East), S("y", "Green", PadControl.West), S("x", "Yellow", PadControl.North),
             S("l", "Rewind", PadControl.LeftShoulder), S("r", "Forward", PadControl.RightShoulder), S("start", "Play", PadControl.Start)], Dpad()),
        // FreeIntv: the three action buttons are B (left), A (right) and Y (top); the disc is the D-pad (8 directions) or the left stick (16);
        // the right stick picks keypad keys 1 to 9 (up, left, right and down are 2, 4, 6 and 8) with its presses 5 and 0, and L2 and R2 are Clear and Enter.
        ["intellivision"] = Make("Intellivision controller",
            [S("b", "Left action button", PadControl.South), S("a", "Right action button", PadControl.East), S("y", "Top action button", PadControl.West),
             S("x", "Last keypad button again", PadControl.North), S("l", "Mini-keypad (left)", PadControl.LeftShoulder), S("r", "Mini-keypad (right)", PadControl.RightShoulder),
             S("l2", "Keypad Clear", PadControl.LeftTrigger), S("r2", "Keypad Enter", PadControl.RightTrigger),
             S("l3", "Keypad 0", PadControl.LeftStick), S("r3", "Keypad 5", PadControl.RightStick),
             S("select", "Swap controllers", PadControl.Back), S("start", "Pause", PadControl.Start)],
            Dpad(), LeftStick("Disc "), RightStick("Keypad ")),
        // VecX: the four buttons are RetroPad A, B, X and Y (1, 2, 3 and 4); the stick is the D-pad.
        ["vectrex"] = Make("Vectrex controller",
            [S("a", "Button 1", PadControl.East), S("b", "Button 2", PadControl.South), S("x", "Button 3", PadControl.North), S("y", "Button 4", PadControl.West),
             S("up", "Stick up", PadControl.DPadUp), S("down", "Stick down", PadControl.DPadDown), S("left", "Stick left", PadControl.DPadLeft), S("right", "Stick right", PadControl.DPadRight)]),
        // The Magnavox Odyssey's controller has three knobs and Reset. Odyemu turns the knobs with keys, which DOSBox Pure presses for the pad
        // (OdysseyGame.PadMapping): Horizontal is D-pad left/right, Vertical D-pad up/down, English L and R, and Reset (which serves) is B.
        ["odyssey"] = Make("Odyssey controller",
            [S("left", "Horizontal left", PadControl.DPadLeft), S("right", "Horizontal right", PadControl.DPadRight),
             S("up", "Vertical up", PadControl.DPadUp), S("down", "Vertical down", PadControl.DPadDown),
             S("l", "English up", PadControl.LeftShoulder), S("r", "English down", PadControl.RightShoulder), S("b", "Reset (serve)", PadControl.South)]),
        // O2EM: the joystick is the D-pad and its Action button is RetroPad B; Y moves the on-screen keyboard, Select shows or hides it and Start
        // presses Enter on it (libretro-o2em, libretro.c: input descriptors and update_input).
        ["odyssey-2"] = Make("Odyssey 2 joystick",
            [S("b", "Action", PadControl.South), S("y", "Move keyboard", PadControl.West),
             S("select", "Show or hide keyboard", PadControl.Back), S("start", "Keyboard Enter", PadControl.Start)], Dpad()),
        // Potator: the Supervision's pad is the D-pad, A and B, Select and Start, mapped to the same RetroPad buttons (libretro/potator,
        // platform/libretro/libretro.c: input descriptors and update_input).
        ["supervision"] = Make("Supervision",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South),
             S("select", "Select", PadControl.Back), S("start", "Start", PadControl.Start)], Dpad()),
        // PokeMini: A and B are A and B, C is R, Power is Select and Shake is L.
        ["pokemini"] = Make("Pokémon Mini",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("r", "C", PadControl.RightShoulder),
             S("select", "Power", PadControl.Back), S("l", "Shake", PadControl.LeftShoulder)], Dpad()),
        // SAME_CDi: the buttons are named as the core names them (Z, X, A and S) on RetroPad B, A, Y and X.
        ["philips-cd-i"] = Make("Philips CD-i controller",
            [S("b", "Z", PadControl.South), S("a", "X", PadControl.East), S("y", "A", PadControl.West), S("x", "S", PadControl.North)], Dpad()),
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
        ["genesis"] = MegaDrive(),
        // The 32X and the Mega CD use the Mega Drive's pads.
        ["sega32"] = MegaDrive(),
        ["segacd"] = MegaDrive(),
        // The Master System and Game Gear have two buttons, and Pause (on the Master System's console, Start on the Game Gear).
        ["sms"] = MasterSystem("Master System pad"),
        // The SG-1000 II pad (SJ-150) has the Master System pad's D-pad and buttons 1 and 2. The SC-3000 came without a pad and was played with
        // the SJ-200 joystick, whose stick and two buttons fill the same slots. The pause is on the console (HOLD on the SG-1000, the RESET key
        // on the SC-3000); PicoDrive takes it from Start (libretro.c, "Button Pause").
        ["sg1000"] = MasterSystem("SG-1000 II pad (SJ-150)"),
        ["sc3000"] = MasterSystem("SJ-200 joystick"),
        ["gamegear"] = Make("Game Gear", [S("b", "1", PadControl.South), S("a", "2", PadControl.East), Start], Dpad()),
        // Flycast: A, B, X and Y are RetroPad B, A, Y and X; the triggers are L2 and R2; the analogue stick is the left stick.
        ["dc"] = Make("Dreamcast controller",
            [S("b", "A", PadControl.South), S("a", "B", PadControl.East), S("y", "X", PadControl.West), S("x", "Y", PadControl.North),
             S("l2", "L", PadControl.LeftTrigger), S("r2", "R", PadControl.RightTrigger), Start],
            Dpad(), LeftStick("Analog stick ")),
        // Virtual Jaguar: A, B and C are RetroPad A, B and Y, Option is Start and Pause is Select. The Pro Controller's X, Y and Z are RetroPad X, L2 and R2
        // (the app sets the core to the Pro Controller, see VirtualJaguarOptions); the keypad is not mapped.
        ["jaguar"] = Make("Atari Jaguar pad",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("y", "C", PadControl.West), S("x", "X", PadControl.North),
             S("l2", "Y", PadControl.LeftTrigger), S("r2", "Z", PadControl.RightTrigger), S("select", "Pause", PadControl.Back), S("start", "Option", PadControl.Start)], Dpad()),
        ["nds"] = Make("Nintendo DS",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("x", "X", PadControl.North), S("y", "Y", PadControl.West),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), Select, Start], Dpad()),
        ["3ds"] = Make("Nintendo 3DS",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("x", "X", PadControl.North), S("y", "Y", PadControl.West),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), S("zl", "ZL", PadControl.LeftTrigger), S("zr", "ZR", PadControl.RightTrigger),
             Select, Start, S("home", "Home", PadControl.Guide)],
            Dpad(), LeftStick("Circle pad "), RightStick("C-stick ")),
        ["ngc"] = Make("GameCube controller",
            [S("a", "A", PadControl.South), S("b", "B", PadControl.West), S("x", "X", PadControl.East), S("y", "Y", PadControl.North),
             S("z", "Z", PadControl.RightShoulder), S("l", "L", PadControl.LeftTrigger), S("r", "R", PadControl.RightTrigger), Start],
            Dpad(), LeftStick("Control stick "), RightStick("C-stick ")),
        // Dolphin's emulated Wii Remote with a Nunchuk. The pointer is the right stick unless the game uses motion (see the Wii pointer option).
        ["wii"] = Make("Wii Remote + Nunchuk",
            [S("a", "A", PadControl.South), S("b", "B", PadControl.RightTrigger), S("one", "1", PadControl.West), S("two", "2", PadControl.North),
             S("minus", "−", PadControl.Back), S("plus", "+", PadControl.Start), S("home", "Home", PadControl.Guide),
             S("shake", "Shake Remote", PadControl.RightShoulder), S("recenter", "Recentre the pointer", PadControl.RightStick),
             S("c", "Nunchuk C", PadControl.LeftShoulder), S("z", "Nunchuk Z", PadControl.LeftTrigger), S("nshake", "Shake Nunchuk", PadControl.LeftStick)],
            Dpad(), LeftStick("Nunchuk stick "), RightStick("Pointer ")),
        // Cemu's emulated Wii U Pro Controller: its buttons sit where a Nintendo pad's do (A at the right).
        ["wiiu"] = Make("Wii U Pro Controller",
            [S("a", "A", PadControl.East), S("b", "B", PadControl.South), S("x", "X", PadControl.North), S("y", "Y", PadControl.West),
             S("l", "L", PadControl.LeftShoulder), S("r", "R", PadControl.RightShoulder), S("zl", "ZL", PadControl.LeftTrigger), S("zr", "ZR", PadControl.RightTrigger),
             S("minus", "−", PadControl.Back), S("plus", "+", PadControl.Start), S("home", "Home", PadControl.Guide),
             S("lsc", "Left stick (press)", PadControl.LeftStick), S("rsc", "Right stick (press)", PadControl.RightStick)],
            Dpad(), LeftStick("Left stick "), RightStick("Right stick ")),
        // The Xbox pads' own names: A at the bottom, B at the right (the reverse of a Nintendo pad's A and B).
        ["xbox360"] = Xbox("Xbox 360 controller", guide: true),
        ["xbox"] = Xbox("Xbox controller", guide: false),
        ["psp"] = Make("PSP",
            [S("cross", "Cross", PadControl.South), S("circle", "Circle", PadControl.East), S("square", "Square", PadControl.West), S("triangle", "Triangle", PadControl.North),
             S("l1", "L", PadControl.LeftShoulder), S("r1", "R", PadControl.RightShoulder), Select, Start],
            Dpad(), LeftStick("Analog stick ")),
        ["psx"] = PlayStation("PlayStation controller (DualShock)"),
        ["ps2"] = PlayStation("PlayStation 2 controller (DualShock 2)"),
        ["ps3"] = PlayStation("PlayStation 3 controller (DualShock 3)"),
    };

    /// <summary>The controller of a platform (the generic RetroPad when it has none of its own).</summary>
    public static PlatformController For(string platformSlug) =>
        ByPlatform.TryGetValue(PlatformCatalog.Canonical(platformSlug), out PlatformController? c) ? c : RetroPad;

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
