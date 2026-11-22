using RommFrontend.Core.Controllers;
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

    private static string AxisButton(int axis, int sign) =>
        $"api:controller,axis:{axis},direction:{(sign > 0 ? "+" : "-")},engine:sdl,maptype:all,threshold:0.500000";

    /// <summary>The slot of the 3DS controller (see <see cref="Controllers.PlatformControllers"/>) to the Azahar setting it is.</summary>
    private static readonly (string Slot, string Key)[] ButtonSlots =
    [
        ("a", "button_a"), ("b", "button_b"), ("x", "button_x"), ("y", "button_y"), ("l", "button_l"), ("r", "button_r"),
        ("zl", "button_zl"), ("zr", "button_zr"), ("start", "button_start"), ("select", "button_select"), ("home", "button_home"),
        ("up", "button_up"), ("down", "button_down"), ("left", "button_left"), ("right", "button_right"),
    ];

    /// <summary>
    /// The settings that differ from the standard ones because the player chose other controls. A 3DS button can be driven by
    /// a button, a trigger or a stick direction. A 3DS stick (the circle pad, the C-stick) is a pair of axes in Azahar, so it can be
    /// moved to the other stick or kept, but not have one direction changed alone.
    /// </summary>
    internal static IReadOnlyList<(string Key, string Value)> Choices(LaunchContext ctx)
    {
        List<(string, string)> changes = new();
        if (!ctx.ControlsCustomised) return changes;
        PlatformController controller = Controllers.PlatformControllers.For("3ds");
        Controllers.PadControl? Chosen(string slot) =>
            ctx.Controls.TryGetValue(slot, out PadControl c) && controller.Find(slot) is { } s && s.Default != c ? c : null;

        foreach ((string? slot, string? key) in ButtonSlots)
        {
            if (Chosen(slot) is not { } control) continue;
            changes.Add((key, control.SdlAxis() is { } axis ? AxisButton(axis.Axis, axis.Sign) : Pad((int)control)));
        }
        foreach ((string? prefix, string? key, int defaultX, int defaultY) in new[] { ("ls", "circle_pad", AxisLeftX, AxisLeftY), ("rs", "c_stick", AxisRightX, AxisRightY) })
        {
            // The axis the player moved a horizontal and a vertical direction onto, or the standard one.
            int Axis(string a, string b, int standard) =>
                (Chosen(prefix + "_" + a) ?? Chosen(prefix + "_" + b))?.SdlAxis() is { Axis: <= 3 } found ? found.Axis : standard;
            int x = Axis("left", "right", defaultX);
            int y = Axis("up", "down", defaultY);
            if (x != defaultX || y != defaultY) changes.Add((key, Stick(x, y)));
        }
        return changes;
    }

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

    /// <summary>Writes the gamepad bindings unless the player has already changed Azahar's controls (then they are left alone).</summary>
    public static void Apply(IniFile ini, LaunchContext? ctx = null)
    {
        // No closing confirmation: it blocks the controller quit combo until it times out.
        ini.Set("UI", @"confirmClose\default", "false");
        ini.Set("UI", "confirmClose", "false");

        string? a = ini.Get(Section, @"profiles\1\button_a")?.Trim('"');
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
        IReadOnlyList<(string Key, string Value)> all = Bindings;
        Dictionary<string, string> chosen = ctx is null ? [] : Choices(ctx).ToDictionary(c => c.Key, c => c.Value);
        foreach ((string? key, string? value) in all)
        {
            ini.Set(Section, $@"profiles\1\{key}\default", "false");
            ini.Set(Section, $@"profiles\1\{key}", $"\"{(chosen.TryGetValue(key, out string? own) ? own : value)}\"");
        }
    }
}
