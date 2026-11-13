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

    /// <summary>DS button name (as in melonDS's config) to the pad's button number or hat direction.</summary>
    internal static IReadOnlyDictionary<string, int> Buttons(GamepadInfo pad, EmulatorHost host)
    {
        // DS A/B/X/Y sit where Nintendo's pads have them: A east, B south, X north, Y west.
        var (south, east, west, north, l, r, select, start, up, right, down, left) = (pad.Family, host.IsLinux) switch
        {
            // Windows (SDL's DualShock 4 driver): Cross, Circle, Square, Triangle, Share, PS, Options, L3, R3, L1, R1, then the D-pad as buttons
            (GamepadFamily.PlayStation, false) => (0, 1, 2, 3, 9, 10, 4, 6, 11, 14, 12, 13),
            // Linux kernel driver: Cross, Circle, Triangle, Square; the D-pad is a hat
            (GamepadFamily.PlayStation, true) => (0, 1, 3, 2, 4, 5, 8, 9, HatUp, HatRight, HatDown, HatLeft),
            // Xbox-style: A, B, X, Y, LB, RB, Back, Start; the D-pad is a hat
            _ => (0, 1, 2, 3, 4, 5, 6, 7, HatUp, HatRight, HatDown, HatLeft),
        };
        return new Dictionary<string, int>
        {
            ["A"] = east, ["B"] = south, ["X"] = north, ["Y"] = west,
            ["L"] = l, ["R"] = r, ["Select"] = select, ["Start"] = start,
            ["Up"] = up, ["Right"] = right, ["Down"] = down, ["Left"] = left,
        };
    }

    /// <summary>The DS profile name must fit 10 characters and be plain letters, digits and spaces.</summary>
    internal static string UserName(string? player)
    {
        var clean = new string((player ?? "").Where(c => c < 128 && (char.IsLetterOrDigit(c) || c == ' ')).ToArray()).Trim();
        return clean.Length > 10 ? clean[..10].Trim() : clean;
    }

    /// <summary>Gives the DS profile the player's name, unless it has been changed from melonDS's default (then it is left alone).</summary>
    public static void ApplyUserName(LaunchContext ctx, IniFile ini)
    {
        var name = UserName(ctx.PlayerName);
        if (name.Length == 0) return;
        var current = ini.Get("Instance0.Firmware", "Username")?.Trim('"');
        if (current is null or "" or "melonDS") ini.Set("Instance0.Firmware", "Username", "\"" + name + "\"");
    }

    public static void Apply(LaunchContext ctx, IniFile ini)
    {
        if (ctx.Gamepad is not { } pad) return;
        ini.Set("Instance0", "JoystickID", "0");
        foreach (var (button, value) in Buttons(pad, ctx.Host)) ini.Set(Section, button, value.ToString());
    }
}
