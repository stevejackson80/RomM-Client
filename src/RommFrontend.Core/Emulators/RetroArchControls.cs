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

    /// <summary>
    /// Beetle Saturn's id for its "3D Control Pad" device: RETRO_DEVICE_SUBCLASS(RETRO_DEVICE_ANALOG, 0) in the core's input.c, which is
    /// ((0 + 1) &lt;&lt; 8) | 5 = 261 (the base ids are from libretro.h and were not re-read; untried with a game).
    /// </summary>
    internal const string Saturn3DPadDevice = "261";

    /// <summary>
    /// Has Beetle Saturn read player 1 as the 3D Control Pad when the player turned that on, and takes the setting out again for any other
    /// launch (retroarch.cfg is shared by every core, and 261 means nothing to the others). Works on Windows and Linux.
    /// </summary>
    public static void ApplyDevice(LaunchContext ctx, FlatCfg cfg)
    {
        bool want = ctx.CorePath is not null && Path.GetFileNameWithoutExtension(ctx.CorePath) == "mednafen_saturn_libretro"
            && ctx.Toggles.Contains(PlatformControllers.Saturn3DPadToggle);
        if (want) cfg.Set("input_libretro_device_p1", Saturn3DPadDevice);
        else cfg.RemoveStartingWith($"input_libretro_device_p1 = \"{Saturn3DPadDevice}\"");
    }

    /// <summary>The joypad driver RetroArch is told to use on Windows. The stable build has no SDL3 driver (it quietly falls back to XInput/DirectInput); SDL2 is in every build.</summary>
    public const string JoypadDriver = "sdl2";

    /// <summary>The key/value lines for the pad: RetroArch's pad stem, kind (btn/axis) and value, with the player's choices for the platform.</summary>
    public static IReadOnlyList<(string Stem, string Kind, string Value)> Binds(string platformSlug = "", IReadOnlyDictionary<string, PadControl>? controls = null)
    {
        // The player's choices, by RetroArch's key stem (a platform's controller slot says which RetroPad control it is).
        Dictionary<string, PadControl> chosen = new();
        if (controls is not null)
            foreach (ControllerSlot slot in PlatformControllers.For(platformSlug).Slots)
                if (controls.TryGetValue(slot.Id, out PadControl control) && PlatformControllers.RetroArchStem(PlatformControllers.RetroPadKey(slot.Id)) is { } stem)
                    chosen[stem] = control;

        List<(string, string, string)> list = new();
        foreach ((string? stem, PadControl standard) in Layout)
        {
            (string? kind, string? value) = (chosen.TryGetValue(stem, out PadControl c) ? c : standard).RetroArch();
            list.Add((stem, kind, value));
        }
        return list;
    }

    /// <summary>The same layout as an autoconfig profile for the pad (name and ids as SDL3 reports them). Kept for reference and tests; the launch writes the binds into retroarch.cfg instead.</summary>
    public static string ProfileText(GamepadInfo pad, string platformSlug = "", IReadOnlyDictionary<string, PadControl>? controls = null)
    {
        StringBuilder text = new();
        text.AppendLine("# Written by RomM Client for the controller in use.");
        text.AppendLine("input_driver = \"" + JoypadDriver + "\"");
        text.AppendLine("input_device = \"" + pad.Name.Replace("\"", "") + "\"");
        text.AppendLine("input_device_display_name = \"" + pad.Name.Replace("\"", "") + "\"");
        if (pad.VendorId != 0) text.AppendLine("input_vendor_id = \"" + pad.VendorId + "\"");
        if (pad.ProductId != 0) text.AppendLine("input_product_id = \"" + pad.ProductId + "\"");
        foreach ((string? stem, string? kind, string? value) in Binds(platformSlug, controls))
            text.AppendLine($"input_{stem}_{kind} = \"{value}\"");
        return text.ToString();
    }

    /// <summary>
    /// Puts the pad's layout in retroarch.cfg as player 1's buttons (Windows; Linux uses RetroArch's own drivers). RetroArch's autoconfig
    /// matches profiles by the pad's name, and the SDL2 driver names pads differently from this app's SDL3 ("PS4 Controller",
    /// "Ultimate Wireless Controller"), so a profile would not be found and the player's choices would be lost. Binds written
    /// here apply to whichever pad is player 1, whatever the core, so autodetect is off. With no pad it is left on.
    /// </summary>
    public static void Apply(LaunchContext ctx, FlatCfg cfg)
    {
        if (ctx.Host.IsLinux) return;
        cfg.Set("input_joypad_driver", JoypadDriver);
        if (ctx.Gamepad is null)
        {
            // The emulator's own controls (or no pad): RetroArch finds the pad itself, so buttons an earlier launch wrote are taken out.
            cfg.RemoveStartingWith("input_player1_");
            cfg.RemoveStartingWith("input_menu_toggle_");
            cfg.Set("input_autodetect_enable", "true");
            return;
        }
        cfg.Set("input_autodetect_enable", "false");
        // Player 1 reads the first joystick unless told otherwise, and virtual devices (vJoy) or another connected pad can be first.
        // The SDL2 driver numbers joysticks the way this app does.
        cfg.Set("input_player1_joypad_index", (ctx.Gamepad.JoystickIndex >= 0 ? ctx.Gamepad.JoystickIndex : 0).ToString());
        foreach ((string? stem, string? kind, string? value) in Binds(ctx.PlatformSlug, ctx.Controls))
            cfg.Set(stem == "menu_toggle" ? $"input_{stem}_{kind}" : $"input_player1_{stem}_{kind}", value);
    }
}
