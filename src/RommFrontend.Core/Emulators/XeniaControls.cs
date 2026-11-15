namespace RommFrontend.Core.Emulators;

/// <summary>
/// Which input system Xenia reads by default. Xenia's "any" reads XInput and SDL together, so with two controllers connected (for
/// example a DualShock 4 and an Xbox-style pad) the one that is not being used can be player 1 through SDL while the one in
/// the player's hands is player 1 through XInput, and the game seems to ignore the pad. Choosing the system that suits the
/// controller being used avoids that. The player's own choice in the emulator options (<c>--hid=</c>) still wins, as it is on the command line.
/// </summary>
public static class XeniaControls
{
    /// <summary>The value for Xenia's <c>hid</c> setting for this controller, or null to leave it as it is.</summary>
    public static string? HidFor(GamepadInfo? pad, EmulatorHost host) => pad switch
    {
        null => null,
        { Family: GamepadFamily.Xbox } when !host.IsLinux => "xinput",   // Xbox-style pads are what XInput is for (Windows only)
        _ => "sdl",
    };

    public static void Apply(LaunchContext ctx, IniFile toml)
    {
        if (HidFor(ctx.Gamepad, ctx.Host) is { } hid) toml.Set("HID", "hid", "\"" + hid + "\"");
    }
}
