using System.Security;
using System.Text;
using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for Cemu. A fresh Cemu has no controller bound, so a game started from a controller-driven frontend would get no input. Player 1's
/// profile (<c>controllerProfiles/controller0.xml</c>) is written at every launch for the pad in use: an emulated Wii U Pro Controller with
/// one or more of Cemu's inputs listening to the pad (Cemu reads every <c>controller</c> in the profile that is connected, and the others
/// simply show as not connected). The profile is the app's: a change made in Cemu's own controller settings is replaced at the next launch
/// (make it on the app's controller screen).
///
/// Cemu's SDL input names a pad by an exact GUID (<c>0_&lt;guid&gt;</c>, the 0 being which of several identical pads), and the GUID Cemu's SDL
/// makes can differ from the one this app's SDL makes for the same pad (an 8BitDo Ultimate: <c>0300f53e…7200</c> in Cemu,
/// <c>0300fa67…7801</c> here, because this app reads it through XInput and Cemu through the raw HID driver). So the profile lists every GUID the
/// pad may have in Cemu (see <see cref="GuidsSeenByCemu"/>), and an Xbox-style pad on Windows is also given Cemu's XInput input, which
/// needs no GUID.
///
/// Cemu numbers a pad's controls: a button by SDL's button number (XInput: the bit of its button flags), and a stick or trigger direction as an
/// axis button (38 + axis for the positive direction, 44 + axis for the negative one). The Wii U Pro Controller's controls are numbered
/// from 1 as listed in <see cref="Buttons"/> (taken from a profile Cemu wrote itself).
/// </summary>
public static class CemuControls
{
    /// <summary>The slot of the Wii U controller (see <see cref="PlatformControllers"/>) and the number Cemu gives that control.</summary>
    internal static readonly (string Slot, int Mapping)[] Buttons =
    [
        ("a", 1), ("b", 2), ("x", 3), ("y", 4), ("l", 5), ("r", 6), ("zl", 7), ("zr", 8), ("plus", 9), ("minus", 10), ("home", 11),
        ("up", 12), ("down", 13), ("left", 14), ("right", 15), ("lsc", 16), ("rsc", 17),
        ("ls_up", 18), ("ls_down", 19), ("ls_left", 20), ("ls_right", 21),
        ("rs_up", 22), ("rs_down", 23), ("rs_left", 24), ("rs_right", 25),
    ];

    /// <summary>The number Cemu gives a control of the pad: SDL's button number, or an axis direction.</summary>
    internal static int ButtonNumber(PadControl c) =>
        c.SdlAxis() is { } axis ? (axis.Sign > 0 ? 38 : 44) + axis.Axis : (int)c;

    public static string ProfilePath(string portableDir) => Path.Combine(portableDir, "controllerProfiles", "controller0.xml");

    /// <summary>Whether Cemu's XInput input also reads the pad (it needs no GUID, just the pad's XInput slot): Xbox-style pads on Windows.</summary>
    internal static bool UsesXInput(GamepadInfo pad, EmulatorHost host) => !host.IsLinux && pad.Family == GamepadFamily.Xbox;

    /// <summary>The XInput slot (0 to 3) of a pad: SDL names XInput pads "XInput Controller #1" for slot 0.</summary>
    internal static int XInputSlot(GamepadInfo pad)
    {
        string name = pad.Name.Trim();
        int hash = name.LastIndexOf('#');
        return hash >= 0 && int.TryParse(name.AsSpan(hash + 1), out int n) && n is >= 1 and <= 4 ? n - 1 : 0;
    }

    /// <summary>The number of an XInput button in Cemu (the bit of XInput's button flags), or null for one XInput does not report (the Guide button).</summary>
    private static int? XInputButton(PadControl c) => c switch
    {
        PadControl.DPadUp => 0, PadControl.DPadDown => 1, PadControl.DPadLeft => 2, PadControl.DPadRight => 3,
        PadControl.Start => 4, PadControl.Back => 5, PadControl.LeftStick => 6, PadControl.RightStick => 7,
        PadControl.LeftShoulder => 8, PadControl.RightShoulder => 9,
        PadControl.South => 12, PadControl.East => 13, PadControl.West => 14, PadControl.North => 15,
        PadControl.Guide => null,
        // Triggers and sideways stick directions are numbered as for SDL. Up and down are the other way round: SDL's Y axis grows downwards,
        // XInput's grows upwards, and Cemu keeps each input's own sign (a stick pushed up read as down on an 8BitDo).
        _ when c.SdlAxis() is { Axis: 1 or 3 } y => (y.Sign > 0 ? 44 : 38) + y.Axis,
        _ => ButtonNumber(c),
    };

    /// <summary>
    /// The GUIDs Cemu's SDL may give this pad. It starts as the pad's own; the desktop app replaces it with one that asks SDL what it sees
    /// with XInput switched off (how Cemu's reads the pad) and adds that (see <see cref="CemuGuids"/>).
    /// </summary>
    public static Func<GamepadInfo, IReadOnlyList<string>> GuidsSeenByCemu { get; set; } = pad => [pad.Guid];

    /// <summary>
    /// The GUIDs to try for a pad, from what SDL reported with XInput off (vendor, product, GUID): the pad's own first, then the one read
    /// through the raw HID driver. Cemu's SDL tags that driver in the last two bytes (<c>7200</c>, an "r") where this app's older or newer
    /// SDL leaves them empty, so both forms are listed.
    /// </summary>
    public static IReadOnlyList<string> CemuGuids(GamepadInfo pad, IEnumerable<(int Vendor, int Product, string Guid)> seenWithoutXInput)
    {
        List<string> list = new() { pad.Guid.Trim().ToLowerInvariant() };
        foreach ((int vendor, int product, string? guid) in seenWithoutXInput)
        {
            if (vendor != pad.VendorId || product != pad.ProductId || guid.Length != 32) continue;
            string g = guid.ToLowerInvariant();
            list.Add(g);
            if (g.EndsWith("0000", StringComparison.Ordinal)) list.Add(g[..28] + "7200");
        }
        return list.Where(g => g.Length == 32).Distinct().ToList();
    }

    private static void Controller(StringBuilder sb, string api, string uuid, string name, IReadOnlyDictionary<string, PadControl> controls, bool xinput)
    {
        PlatformController controller = PlatformControllers.For("wiiu");
        sb.Append("\t<controller>\n\t\t<api>").Append(api).Append("</api>\n\t\t<uuid>").Append(SecurityElement.Escape(uuid)).Append("</uuid>\n");
        sb.Append("\t\t<display_name>").Append(SecurityElement.Escape(name)).Append("</display_name>\n");
        // Rumble is a strength from 0 (off, Cemu's own default for a new profile) to 1.
        sb.Append("\t\t<motion>false</motion>\n\t\t<rumble>1</rumble>\n");
        foreach (string? part in new[] { "axis", "rotation", "trigger" })
            sb.Append("\t\t<").Append(part).Append(">\n\t\t\t<deadzone>0.25</deadzone>\n\t\t\t<range>1</range>\n\t\t</").Append(part).Append(">\n");
        sb.Append("\t\t<mappings>\n");
        foreach ((string? slot, int mapping) in Buttons)
        {
            PadControl control = controls.TryGetValue(slot, out PadControl chosen) ? chosen : controller.Find(slot)!.Default;
            int? button = xinput ? XInputButton(control) : ButtonNumber(control);
            if (button is null) continue;
            sb.Append("\t\t\t<entry>\n\t\t\t\t<mapping>").Append(mapping).Append("</mapping>\n\t\t\t\t<button>")
              .Append(button).Append("</button>\n\t\t\t</entry>\n");
        }
        sb.Append("\t\t</mappings>\n\t</controller>\n");
    }

    /// <summary>The profile for this pad with these choices (a slot with no choice is on the control the controller screen starts with).</summary>
    internal static string Profile(GamepadInfo pad, IReadOnlyDictionary<string, PadControl> controls, EmulatorHost host, IReadOnlyList<string>? sdlGuids = null)
    {
        StringBuilder sb = new("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<emulated_controller>\n\t<type>Wii U Pro Controller</type>\n");
        // XInput is the fallback for when the GUID Cemu's SDL gives the pad could not be found (only the app's own is listed): with it found,
        // the SDL input does the work, so a pad that does not connect through SDL shows up at once instead of being covered by XInput.
        bool sdlKnown = sdlGuids is { Count: > 1 };
        if (UsesXInput(pad, host) && !sdlKnown)
            Controller(sb, "XInput", XInputSlot(pad).ToString(), pad.DisplayName, controls, xinput: true);
        foreach (string guid in sdlGuids ?? [pad.Guid.Trim().ToLowerInvariant()])
            if (guid.Length > 0) Controller(sb, "SDLController", "0_" + guid, pad.DisplayName, controls, xinput: false);
        sb.Append("</emulated_controller>\n");
        return sb.ToString();
    }

    /// <summary>Writes player 1's profile for the pad in use. With no pad (or one with no GUID) the file is left as it is.</summary>
    public static void Apply(LaunchContext ctx, string portableDir)
    {
        if (ctx.Gamepad is not { Guid.Length: > 0 } pad) return;
        string file = ProfilePath(portableDir);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        IReadOnlyList<string> guids;
        try { guids = GuidsSeenByCemu(pad); } catch (Exception e) when (e is not OperationCanceledException) { guids = [pad.Guid.Trim().ToLowerInvariant()]; }
        string text = Profile(pad, ctx.Controls, ctx.Host, guids);
        if (!File.Exists(file) || File.ReadAllText(file) != text) File.WriteAllText(file, text, new UTF8Encoding(false));
    }
}
