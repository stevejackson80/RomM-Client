namespace RommFrontend.Core.Emulators;

/// <summary>
/// Default controls for Azahar. A fresh Azahar only has keyboard keys bound, so a gamepad does nothing until it is mapped by
/// hand in its settings. This binds every connected gamepad (Xbox, DualShock, DualSense...) through SDL's controller layer,
/// using Azahar's own "xinput" layout: the 3DS buttons sit where they do physically, so A is the east (right) button.
/// </summary>
public static class AzaharControls
{
    private const string Section = "Controls";

    /// <summary>Azahar's untouched keyboard binding for the A button. While it is still this, the player hasn't set anything up.</summary>
    private const string PristineA = "code:65,engine:keyboard";

    // SDL's game-controller numbering.
    private const int BtnA = 0, BtnB = 1, BtnX = 2, BtnY = 3, BtnBack = 4, BtnGuide = 5, BtnStart = 6,
        BtnLeftShoulder = 9, BtnRightShoulder = 10, BtnUp = 11, BtnDown = 12, BtnLeft = 13, BtnRight = 14;
    private const int AxisLeftX = 0, AxisLeftY = 1, AxisRightX = 2, AxisRightY = 3, AxisLeftTrigger = 4, AxisRightTrigger = 5;

    private static string Pad(int button) => $"api:controller,button:{button},engine:sdl,maptype:all";
    private static string Trigger(int axis) => $"api:controller,axis:{axis},direction:+,engine:sdl,maptype:all,threshold:0.500000";
    private static string Stick(int x, int y) => $"api:controller,axis_x:{x},axis_y:{y},deadzone:0.100000,engine:sdl,maptype:all";

    public static IReadOnlyList<(string Key, string Value)> Bindings { get; } =
    [
        ("button_a", Pad(BtnB)), ("button_b", Pad(BtnA)), ("button_x", Pad(BtnY)), ("button_y", Pad(BtnX)),
        ("button_up", Pad(BtnUp)), ("button_down", Pad(BtnDown)), ("button_left", Pad(BtnLeft)), ("button_right", Pad(BtnRight)),
        ("button_l", Pad(BtnLeftShoulder)), ("button_r", Pad(BtnRightShoulder)),
        ("button_start", Pad(BtnStart)), ("button_select", Pad(BtnBack)),
        ("button_zl", Trigger(AxisLeftTrigger)), ("button_zr", Trigger(AxisRightTrigger)),
        ("button_home", Pad(BtnGuide)),
        ("circle_pad", Stick(AxisLeftX, AxisLeftY)),
        ("c_stick", Stick(AxisRightX, AxisRightY)),
    ];

    /// <summary>Keys the app presses itself: Azahar has no save-on-exit, so "Quick Save" is pressed as the game closes and "Quick Load" after it starts.</summary>
    public static readonly ushort[] QuickSaveChord = [WindowKeys.Ctrl, WindowKeys.Shift, WindowKeys.F(5)];
    public static readonly ushort[] QuickLoadChord = [WindowKeys.Ctrl, WindowKeys.Shift, WindowKeys.F(7)];

    /// <summary>Writes the gamepad bindings unless the player has already changed Azahar's controls (then they are left alone).</summary>
    public static void Apply(IniFile ini)
    {
        ini.Set("UI", @"Shortcuts\Main%20Window\Quick%20Save\KeySeq\default", "false");
        ini.Set("UI", @"Shortcuts\Main%20Window\Quick%20Save\KeySeq", "Ctrl+Shift+F5");
        ini.Set("UI", @"Shortcuts\Main%20Window\Quick%20Load\KeySeq\default", "false");
        ini.Set("UI", @"Shortcuts\Main%20Window\Quick%20Load\KeySeq", "Ctrl+Shift+F7");

        // The first time a state is loaded Azahar shows a modal "savestates are not a replacement for saves" box, which would
        // freeze the automatic resume until someone clicked it.
        ini.Set("UI", @"saveStateWarning\default", "false");
        ini.Set("UI", "saveStateWarning", "false");

        // No closing confirmation: it blocks the controller quit combo until it times out.
        ini.Set("UI", @"confirmClose\default", "false");
        ini.Set("UI", "confirmClose", "false");

        var a = ini.Get(Section, @"profiles\1\button_a")?.Trim('"');
        if (a is not null && a != PristineA && !a.Contains("api:controller", StringComparison.Ordinal)) return;   // the player's own setup

        if (ini.Get(Section, @"profiles\size") is null)
        {
            ini.Set(Section, "profile", "0");
            ini.Set(Section, @"profiles\size", "1");
            ini.Set(Section, @"profiles\1\name", "Default");
        }
        // "All controllers": the bindings follow whichever gamepad is plugged in, rather than one particular device.
        ini.Set(Section, @"profiles\1\input_maptype\default", "false");
        ini.Set(Section, @"profiles\1\input_maptype", "0");
        foreach (var (key, value) in Bindings)
        {
            ini.Set(Section, $@"profiles\1\{key}\default", "false");
            ini.Set(Section, $@"profiles\1\{key}", $"\"{value}\"");
        }
    }
}
