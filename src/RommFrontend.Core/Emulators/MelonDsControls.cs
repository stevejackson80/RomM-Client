using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// melonDS starts with every controller button unassigned. It reads a pad through SDL's raw joystick interface (button
/// numbers, not named buttons), so the numbers depend on the kind of pad: they are chosen from the controller the player is
/// using. A PlayStation pad's numbers were read from melonDS itself (its input dialog, which counts from 1) with a DualShock 4
/// on USB: its D-pad is four buttons there, while an Xbox-style pad has a hat.
/// </summary>
public static class MelonDsControls
{
    private const string Section = "Instance0.Joystick";

    // The hat directions melonDS stores (SDL's: up 1, right 2, down 4, left 8) are marked with 0x100.
    private const int HatUp = 0x101, HatRight = 0x102, HatDown = 0x104, HatLeft = 0x108;

    /// <summary>The number (or hat direction) melonDS uses for each control of this kind of pad. Triggers, sticks, the guide button and stick clicks have none: melonDS binds only buttons.</summary>
    internal static IReadOnlyDictionary<Controllers.PadControl, int> RawNumbers(GamepadInfo pad, EmulatorHost host)
    {
        (int south, int east, int west, int north, int l, int r, int select, int start, int up, int right, int down, int left) = Tuple(pad, host);
        return new Dictionary<Controllers.PadControl, int>
        {
            [Controllers.PadControl.South] = south, [Controllers.PadControl.East] = east, [Controllers.PadControl.West] = west, [Controllers.PadControl.North] = north,
            [Controllers.PadControl.LeftShoulder] = l, [Controllers.PadControl.RightShoulder] = r,
            [Controllers.PadControl.Back] = select, [Controllers.PadControl.Start] = start,
            [Controllers.PadControl.DPadUp] = up, [Controllers.PadControl.DPadRight] = right, [Controllers.PadControl.DPadDown] = down, [Controllers.PadControl.DPadLeft] = left,
        };
    }

    private static readonly (string Slot, string Button)[] SlotMap =
        [("a", "A"), ("b", "B"), ("x", "X"), ("y", "Y"), ("l", "L"), ("r", "R"), ("select", "Select"), ("start", "Start"),
         ("up", "Up"), ("right", "Right"), ("down", "Down"), ("left", "Left")];

    private static (int South, int East, int West, int North, int L, int R, int Select, int Start, int Up, int Right, int Down, int Left) Tuple(GamepadInfo pad, EmulatorHost host) =>
        (pad.Family, host.IsLinux) switch
        {
            // Windows (SDL's DualShock 4 driver): Cross, Circle, Square, Triangle, Share, PS, Options, L3, R3, L1, R1, then the D-pad as buttons
            (GamepadFamily.PlayStation, false) => (0, 1, 2, 3, 9, 10, 4, 6, 11, 14, 12, 13),
            // Linux kernel driver: Cross, Circle, Triangle, Square; the D-pad is a hat
            (GamepadFamily.PlayStation, true) => (0, 1, 3, 2, 4, 5, 8, 9, HatUp, HatRight, HatDown, HatLeft),
            // Xbox-style: A, B, X, Y, LB, RB, Back, Start; the D-pad is a hat
            _ => (0, 1, 2, 3, 4, 5, 6, 7, HatUp, HatRight, HatDown, HatLeft),
        };

    /// <summary>
    /// DS button name (as in melonDS's config) to the pad's button number or hat direction. DS A/B/X/Y sit where Nintendo's pads have
    /// them (A east, B south, X north, Y west) unless the player chose other controls on the controller screen; a control melonDS
    /// can't bind (a trigger or a stick) is ignored and the standard one kept.
    /// </summary>
    internal static IReadOnlyDictionary<string, int> Buttons(GamepadInfo pad, EmulatorHost host, IReadOnlyDictionary<string, Controllers.PadControl>? controls = null)
    {
        IReadOnlyDictionary<PadControl, int> raw = RawNumbers(pad, host);
        PlatformController standard = Controllers.PlatformControllers.For("nds");
        Dictionary<string, int> buttons = new();
        foreach ((string? slot, string? button) in SlotMap)
        {
            PadControl control = controls is not null && controls.TryGetValue(slot, out PadControl chosen) ? chosen : standard.Find(slot)!.Default;
            buttons[button] = raw.TryGetValue(control, out int number) ? number : raw[standard.Find(slot)!.Default];
        }
        return buttons;
    }

    /// <summary>The DS profile name must fit 10 characters and be plain letters, digits and spaces.</summary>
    internal static string UserName(string? player)
    {
        string clean = new string((player ?? "").Where(c => c < 128 && (char.IsLetterOrDigit(c) || c == ' ')).ToArray()).Trim();
        return clean.Length > 10 ? clean[..10].Trim() : clean;
    }

    /// <summary>Gives the DS profile the player's name and makes melonDS use it, unless the name has been changed from melonDS's default (then it is left alone).</summary>
    public static void ApplyUserName(LaunchContext ctx, IniFile ini)
    {
        string name = UserName(ctx.PlayerName);
        if (name.Length == 0) return;
        string? current = ini.Get("Instance0.Firmware", "Username")?.Trim('"');
        if (current is null or "" or "melonDS") ini.Set("Instance0.Firmware", "Username", "\"" + name + "\"");
        // melonDS (with no firmware file of its own) only uses the name in its settings when told to: otherwise the built-in firmware calls the
        // player "melonDS" whatever the setting says.
        if (ini.Get("Instance0.Firmware", "Username")?.Trim('"') == name) ini.Set("Instance0.Firmware", "OverrideSettings", "true");
    }

    public static void Apply(LaunchContext ctx, IniFile ini)
    {
        if (ctx.Gamepad is not { } pad) return;
        // melonDS names its pad by its place in the list of every joystick, so the pad in use is not always the first.
        ini.Set("Instance0", "JoystickID", Math.Max(pad.JoystickIndex, 0).ToString());
        foreach ((string? button, int value) in Buttons(pad, ctx.Host, ctx.Controls)) ini.Set(Section, button, value.ToString());
    }
}
