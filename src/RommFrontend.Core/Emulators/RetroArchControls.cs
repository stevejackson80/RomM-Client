using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// RetroArch's button layout for the pad in use, on Windows (where this app has RetroArch read pads through its SDL3 driver).
/// RetroArch picks a "controller profile" for each pad by its name and USB ids, and when none was made for the SDL3 driver it can
/// take one made for another driver (an 8BitDo's DirectInput profile, say), whose button numbers mean different buttons here: the
/// left stick then moved the menu the wrong way round and nothing else worked. A profile written for the SDL3 driver and the exact
/// pad is chosen ahead of those. The numbers are SDL's gamepad layout, which RetroArch's SDL drivers use for every pad SDL
/// recognises (Xbox, PlayStation, Switch Pro...), so one table fits them all.
/// </summary>
public static class RetroArchControls
{
    public const string ProfileFile = "RomM controller.cfg";

    // RetroPad control, then SDL's gamepad button or axis that drives it (buttons: south 0, east 1, west 2, north 3, back 4, guide 5,
    // start 6, left stick 7, right stick 8, left shoulder 9, right shoulder 10, d-pad up 11, down 12, left 13, right 14;
    // axes: left X 0, left Y 1, right X 2, right Y 3, left trigger 4, right trigger 5).
    internal static readonly (string Key, string Value)[] Layout =
    [
        ("input_b_btn", "0"), ("input_a_btn", "1"), ("input_y_btn", "2"), ("input_x_btn", "3"),
        ("input_select_btn", "4"), ("input_start_btn", "6"),
        ("input_up_btn", "11"), ("input_down_btn", "12"), ("input_left_btn", "13"), ("input_right_btn", "14"),
        ("input_l_btn", "9"), ("input_r_btn", "10"),
        ("input_l2_axis", "+4"), ("input_r2_axis", "+5"),
        ("input_l3_btn", "7"), ("input_r3_btn", "8"),
        ("input_l_x_plus_axis", "+0"), ("input_l_x_minus_axis", "-0"), ("input_l_y_plus_axis", "+1"), ("input_l_y_minus_axis", "-1"),
        ("input_r_x_plus_axis", "+2"), ("input_r_x_minus_axis", "-2"), ("input_r_y_plus_axis", "+3"), ("input_r_y_minus_axis", "-3"),
        ("input_menu_toggle_btn", "5"),
    ];

    /// <summary>The profile for this pad (name and ids as the SDL3 driver reports them).</summary>
    public static string ProfileText(GamepadInfo pad)
    {
        var text = new StringBuilder();
        text.AppendLine("# Written by RomM Client for the controller in use.");
        text.AppendLine("input_driver = \"sdl3\"");
        text.AppendLine("input_device = \"" + pad.Name.Replace("\"", "") + "\"");
        text.AppendLine("input_device_display_name = \"" + pad.Name.Replace("\"", "") + "\"");
        if (pad.VendorId != 0) text.AppendLine("input_vendor_id = \"" + pad.VendorId + "\"");
        if (pad.ProductId != 0) text.AppendLine("input_product_id = \"" + pad.ProductId + "\"");
        foreach (var (key, value) in Layout) text.AppendLine($"{key} = \"{value}\"");
        return text.ToString();
    }

    public static string ProfilePath(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "autoconfig", "sdl3", ProfileFile);

    /// <summary>Writes the profile for the connected pad (Windows only; Linux uses RetroArch's own drivers). With no pad nothing is written.</summary>
    public static void Apply(LaunchContext ctx)
    {
        if (ctx.Host.IsLinux || ctx.Gamepad is not { } pad) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath(ctx))!);
        File.WriteAllText(ProfilePath(ctx), ProfileText(pad), new UTF8Encoding(false));
    }
}
