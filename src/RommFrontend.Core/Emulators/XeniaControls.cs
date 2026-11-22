using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for Xenia. Xenia has no way to move a pad's buttons itself (through XInput its layout is fixed), so two things are done:
///
/// 1. Which input system it reads by default. Xenia's "any" reads XInput and SDL together, so with two controllers connected (for
///    example a DualShock 4 and an Xbox-style pad) the one that is not being used can be player 1 through SDL while the one in the
///    player's hands is player 1 through XInput, and the game seems to ignore the pad. Choosing the system that suits the controller
///    being used avoids that. The player's own choice in the emulator options (<c>--hid=</c>) still wins, as it is on the command line.
/// 2. When the player has changed a control on the controller screen, Xenia is switched to its SDL input and given SDL's mapping for
///    the pad rewritten to move the control (see <see cref="SdlMappingRemap"/>), so the game sees the pad as the player set it up.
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

    /// <summary>The slot of the Xbox 360 controller and the gamepad output SDL reports for it.</summary>
    private static readonly (string Slot, string Output)[] Outputs =
    [
        ("xa", "a"), ("xb", "b"), ("xx", "x"), ("xy", "y"), ("lb", "leftshoulder"), ("rb", "rightshoulder"),
        ("lt", "lefttrigger"), ("rt", "righttrigger"), ("lsc", "leftstick"), ("rsc", "rightstick"),
        ("back", "back"), ("start", "start"), ("guide", "guide"),
        ("up", "dpup"), ("down", "dpdown"), ("left", "dpleft"), ("right", "dpright"),
    ];

    /// <summary>The player's choices as outputs of the pad taken from other inputs (only the ones they changed).</summary>
    internal static IReadOnlyDictionary<string, string> Remap(LaunchContext ctx)
    {
        Dictionary<string, string> map = new();
        PlatformController controller = PlatformControllers.For("xbox360");
        foreach ((string? slot, string? output) in Outputs)
            if (ctx.Controls.TryGetValue(slot, out PadControl chosen) && controller.Find(slot) is { } standard && standard.Default != chosen)
                map[output] = chosen.Input();
        // A stick is moved as a whole: its horizontal axis from where the left or right direction was put, and the same for vertical.
        foreach ((string? a, string? b, string? output) in new[] { ("ls_left", "ls_right", "leftx"), ("ls_up", "ls_down", "lefty"), ("rs_left", "rs_right", "rightx"), ("rs_up", "rs_down", "righty") })
            foreach (string? slot in new[] { a, b })
                if (ctx.Controls.TryGetValue(slot, out PadControl chosen) && controller.Find(slot) is { } standard && standard.Default != chosen && chosen.IsStickDirection())
                {
                    map[output] = chosen.Input();
                    break;
                }
        return map;
    }

    /// <summary>SDL's mapping for the pad with the player's choices in it, or null when there is nothing to change.</summary>
    internal static string? Mapping(LaunchContext ctx) =>
        ctx.ControlsCustomised && ctx.Gamepad is { Mapping.Length: > 0 } pad && PlatformCatalog.Canonical(ctx.PlatformSlug) == "xbox360"
            ? SdlMappingRemap.Build(pad.Mapping, Remap(ctx))
            : null;

    public static void Apply(LaunchContext ctx, IniFile toml)
    {
        string? hid = Mapping(ctx) is not null ? "sdl" : HidFor(ctx.Gamepad, ctx.Host);
        if (hid is not null) toml.Set("HID", "hid", "\"" + hid + "\"");
    }

    /// <summary>The environment variable that gives SDL the rewritten mapping, or nothing.</summary>
    public static IReadOnlyDictionary<string, string>? Environment(LaunchContext ctx) =>
        Mapping(ctx) is { } mapping ? new Dictionary<string, string> { ["SDL_GAMECONTROLLERCONFIG"] = mapping } : null;
}
