namespace RommFrontend.Core.Emulators;

/// <summary>
/// melonDS starts with every controller button unassigned. It reads a pad through SDL's raw joystick interface (button
/// numbers, not named buttons), so the numbers depend on the kind of pad: they are chosen from the controller the player is
/// using. The D-pad is the pad's first hat. On Windows the app also asks SDL for its plain XInput / DirectInput drivers
/// (see <see cref="WindowsEnvironment"/>), because the newer "HIDAPI" driver numbers a PlayStation pad's buttons differently.
/// </summary>
public static class MelonDsControls
{
    private const string Section = "Instance0.Joystick";

    // The hat directions melonDS stores (SDL's: up 1, right 2, down 4, left 8) are marked with 0x100.
    private const int HatUp = 0x101, HatRight = 0x102, HatDown = 0x104, HatLeft = 0x108;

    /// <summary>Environment melonDS is started with (set in the catalog) so a pad's buttons are numbered the way <see cref="Buttons"/> expects.</summary>
    public static readonly IReadOnlyDictionary<string, string> WindowsEnvironment = new Dictionary<string, string> { ["SDL_JOYSTICK_HIDAPI"] = "0" };

    /// <summary>DS button name (as in melonDS's config) to the pad's button number or hat direction.</summary>
    internal static IReadOnlyDictionary<string, int> Buttons(GamepadInfo pad, EmulatorHost host)
    {
        // DS A/B/X/Y sit where Nintendo's pads have them: A east, B south, X north, Y west.
        var (south, east, west, north, l, r, select, start) = (pad.Family, host.IsLinux) switch
        {
            (GamepadFamily.PlayStation, false) => (1, 2, 0, 3, 4, 5, 8, 9),    // DirectInput DualShock 4: Square, Cross, Circle, Triangle
            (GamepadFamily.PlayStation, true) => (0, 1, 3, 2, 4, 5, 8, 9),     // Linux kernel driver: Cross, Circle, Triangle, Square
            _ => (0, 1, 2, 3, 4, 5, 6, 7),                                     // Xbox-style: A, B, X, Y, LB, RB, Back, Start
        };
        return new Dictionary<string, int>
        {
            ["A"] = east, ["B"] = south, ["X"] = north, ["Y"] = west,
            ["L"] = l, ["R"] = r, ["Select"] = select, ["Start"] = start,
            ["Up"] = HatUp, ["Right"] = HatRight, ["Down"] = HatDown, ["Left"] = HatLeft,
        };
    }

    public static void Apply(LaunchContext ctx, IniFile ini)
    {
        if (ctx.Gamepad is not { } pad) return;
        ini.Set("Instance0", "JoystickID", "0");
        foreach (var (button, value) in Buttons(pad, ctx.Host)) ini.Set(Section, button, value.ToString());
    }
}
