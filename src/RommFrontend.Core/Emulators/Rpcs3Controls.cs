using RommFrontend.Core.Controllers;
using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for RPCS3. A fresh RPCS3 maps player 1 to the keyboard, so a game started from a controller-driven frontend would
/// have no working pad. The app writes its own input profile ("romm") for the connected controller and starts the game with
/// it (<c>--input-config romm</c>), leaving the player's own profiles alone. It uses RPCS3's SDL pad handler, which reads every
/// pad SDL recognises (Xbox, PlayStation, Switch Pro...) on both Windows and Linux, names a pad "&lt;SDL name&gt; 1", and has these
/// default button names (taken from RPCS3's sdl_pad_handler).
/// </summary>
public static class Rpcs3Controls
{
    public const string ProfileName = "romm";

    /// <summary>The PlayStation control, then the SDL pad control that drives it.</summary>
    internal static readonly (string Control, string Button)[] Buttons =
    [
        ("Left Stick Left", "LS X-"), ("Left Stick Down", "LS Y-"), ("Left Stick Right", "LS X+"), ("Left Stick Up", "LS Y+"),
        ("Right Stick Left", "RS X-"), ("Right Stick Down", "RS Y-"), ("Right Stick Right", "RS X+"), ("Right Stick Up", "RS Y+"),
        ("Start", "Start"), ("Select", "Back"), ("PS Button", "Guide"),
        ("Square", "West"), ("Cross", "South"), ("Circle", "East"), ("Triangle", "North"),
        ("Left", "Left"), ("Down", "Down"), ("Right", "Right"), ("Up", "Up"),
        ("R1", "RB"), ("R2", "RT"), ("R3", "RS"), ("L1", "LB"), ("L2", "LT"), ("L3", "LS"),
    ];

    /// <summary>The PlayStation control as RPCS3 names it, to the slot of the platform's controller it is.</summary>
    private static readonly Dictionary<string, string> SlotOf = new()
    {
        ["Left Stick Left"] = "ls_left", ["Left Stick Down"] = "ls_down", ["Left Stick Right"] = "ls_right", ["Left Stick Up"] = "ls_up",
        ["Right Stick Left"] = "rs_left", ["Right Stick Down"] = "rs_down", ["Right Stick Right"] = "rs_right", ["Right Stick Up"] = "rs_up",
        ["Start"] = "start", ["Select"] = "select", ["PS Button"] = "analog",
        ["Square"] = "square", ["Cross"] = "cross", ["Circle"] = "circle", ["Triangle"] = "triangle",
        ["Left"] = "left", ["Down"] = "down", ["Right"] = "right", ["Up"] = "up",
        ["R1"] = "r1", ["R2"] = "r2", ["R3"] = "r3", ["L1"] = "l1", ["L2"] = "l2", ["L3"] = "l3",
    };

    /// <summary>Numbers the SDL handler starts from (its own defaults): without them a stick with no dead zone would drift.</summary>
    internal static readonly (string Setting, string Value)[] Tuning =
    [
        ("Left Stick Deadzone", "8000"), ("Right Stick Deadzone", "8000"),
        ("Left Stick Anti-Deadzone", "4259"), ("Right Stick Anti-Deadzone", "4259"),
        ("Left Trigger Threshold", "0"), ("Right Trigger Threshold", "0"),
        ("Color Value R", "0"), ("Color Value G", "0"), ("Color Value B", "20"),
        ("Blink LED when battery is below 20%", "false"), ("Use LED as a battery indicator", "false"),
        ("LED battery indicator brightness", "10"), ("Player LED enabled", "true"),
    ];

    /// <summary>
    /// How RPCS3's SDL handler names a pad: the pad's name and a number, counting pads of the same name from 1. The name must be
    /// the one RPCS3's own copy of SDL gives; this app's copy can add " #1" for Xbox-style (XInput) pads ("XInput Controller #1"
    /// where RPCS3 sees "XInput Controller"), which made RPCS3 report "Adding empty device" and ignore the pad. A "#n" suffix is the
    /// pad's position, so it becomes the number.
    /// </summary>
    public static string DeviceName(GamepadInfo pad)
    {
        string name = pad.Name.Trim();
        int hash = name.LastIndexOf(" #", StringComparison.Ordinal);
        if (hash > 0 && int.TryParse(name.AsSpan(hash + 2), out int number) && number > 0)
            return name[..hash] + " " + number;
        return name + " 1";
    }

    private static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    /// <summary>The profile file: player 1 on the connected pad, nobody else, with any control the player set up for this pad changed.</summary>
    public static string ProfileText(GamepadInfo pad, IReadOnlyDictionary<string, Controllers.PadControl>? controls = null)
    {
        StringBuilder text = new();
        text.AppendLine("Player 1 Input:");
        text.AppendLine("  Handler: SDL");
        text.AppendLine("  Device: " + Quote(DeviceName(pad)));
        text.AppendLine("  Config:");
        foreach ((string? control, string? button) in Buttons)
            text.AppendLine($"    {control}: {(controls is not null && SlotOf.TryGetValue(control, out string? slot) && controls.TryGetValue(slot, out PadControl chosen) ? chosen.Rpcs3() : button)}");
        foreach ((string? setting, string? value) in Tuning) text.AppendLine($"    {setting}: {value}");
        text.AppendLine("  Buddy Device: \"\"");
        return text.ToString();
    }

    /// <summary>RPCS3's global input profiles live in input_configs/global under its settings folder.</summary>
    public static string ProfilePath(LaunchContext ctx) =>
        Path.Combine(Rpcs3Setup.ConfigDir(ctx), "input_configs", "global", ProfileName + ".yml");

    /// <summary>Writes the profile for the connected controller. With none connected nothing is written and the game is started without it.</summary>
    public static void Apply(LaunchContext ctx)
    {
        if (ctx.Gamepad is not { } pad) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath(ctx))!);
        File.WriteAllText(ProfilePath(ctx), ProfileText(pad, ctx.Controls), new UTF8Encoding(false));
    }

    /// <summary>The command-line option that makes RPCS3 use the profile, or "" when no controller is connected.</summary>
    public static string Argument(LaunchContext ctx) => ctx.Gamepad is null ? "" : $" --input-config {ProfileName}";
}
