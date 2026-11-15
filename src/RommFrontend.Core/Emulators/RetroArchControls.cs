using System.Text;
using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// RetroArch's button layout for the pad in use, on Windows (where this app has RetroArch read pads through its SDL3 driver).
/// RetroArch picks a "controller profile" for each pad by its name and USB ids, and when none was made for the SDL3 driver it can
/// take one made for another driver (an 8BitDo's DirectInput profile, say), whose button numbers mean different buttons here: the
/// left stick then moved the menu the wrong way round and nothing else worked. A profile written for the SDL3 driver and the exact
/// pad is chosen ahead of those. The numbers are SDL's gamepad layout, which RetroArch's SDL drivers use for every pad SDL
/// recognises (Xbox, PlayStation, Switch Pro...), so one table fits them all. Anything the player set up for this pad and platform
/// on the controller screen replaces the default for that control.
/// </summary>
public static class RetroArchControls
{
    public const string ProfileFile = "RomM controller.cfg";

    /// <summary>RetroArch's own pad (key stem) and the gamepad control that drives it unless the player chose another.</summary>
    internal static readonly (string Stem, PadControl Control)[] Layout =
    [
        ("b", PadControl.South), ("a", PadControl.East), ("y", PadControl.West), ("x", PadControl.North),
        ("select", PadControl.Back), ("start", PadControl.Start),
        ("up", PadControl.DPadUp), ("down", PadControl.DPadDown), ("left", PadControl.DPadLeft), ("right", PadControl.DPadRight),
        ("l", PadControl.LeftShoulder), ("r", PadControl.RightShoulder), ("l2", PadControl.LeftTrigger), ("r2", PadControl.RightTrigger),
        ("l3", PadControl.LeftStick), ("r3", PadControl.RightStick),
        ("l_x_plus", PadControl.LeftStickRight), ("l_x_minus", PadControl.LeftStickLeft), ("l_y_plus", PadControl.LeftStickDown), ("l_y_minus", PadControl.LeftStickUp),
        ("r_x_plus", PadControl.RightStickRight), ("r_x_minus", PadControl.RightStickLeft), ("r_y_plus", PadControl.RightStickDown), ("r_y_minus", PadControl.RightStickUp),
        ("menu_toggle", PadControl.Guide),
    ];

    /// <summary>The profile for this pad (name and ids as the SDL3 driver reports them), with the player's choices for the platform.</summary>
    public static string ProfileText(GamepadInfo pad, string platformSlug = "", IReadOnlyDictionary<string, PadControl>? controls = null)
    {
        // The player's choices, by RetroArch's key stem (a platform's controller slot says which RetroPad control it is).
        var chosen = new Dictionary<string, PadControl>();
        if (controls is not null)
            foreach (var slot in PlatformControllers.For(platformSlug).Slots)
                if (controls.TryGetValue(slot.Id, out var control) && PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(slot.Id)) is { } stem)
                    chosen[stem] = control;

        var text = new StringBuilder();
        text.AppendLine("# Written by RomM Client for the controller in use.");
        text.AppendLine("input_driver = \"sdl3\"");
        text.AppendLine("input_device = \"" + pad.Name.Replace("\"", "") + "\"");
        text.AppendLine("input_device_display_name = \"" + pad.Name.Replace("\"", "") + "\"");
        if (pad.VendorId != 0) text.AppendLine("input_vendor_id = \"" + pad.VendorId + "\"");
        if (pad.ProductId != 0) text.AppendLine("input_product_id = \"" + pad.ProductId + "\"");
        foreach (var (stem, standard) in Layout)
        {
            var (kind, value) = (chosen.TryGetValue(stem, out var c) ? c : standard).RetroArch();
            text.AppendLine($"input_{stem}_{kind} = \"{value}\"");
        }
        return text.ToString();
    }

    public static string ProfilePath(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "autoconfig", "sdl3", ProfileFile);

    /// <summary>Writes the profile for the connected pad (Windows only; Linux uses RetroArch's own drivers). With no pad nothing is written.</summary>
    public static void Apply(LaunchContext ctx)
    {
        if (ctx.Host.IsLinux || ctx.Gamepad is not { } pad) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath(ctx))!);
        File.WriteAllText(ProfilePath(ctx), ProfileText(pad, ctx.PlatformSlug, ctx.Controls), new UTF8Encoding(false));
    }
}
