using RommFrontend.Core.Controllers;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for PPSSPP on Windows. <c>controls.ini</c> has a line for each PSP control, such as <c>Cross = 20-96,10-189</c>: one part for
/// each device, a device number and a code, comma separated. An Xbox-style pad is read through XInput (device 20), a PlayStation pad as a
/// generic pad (device 10). Every launch, the part for the pad in use is written for every control from the controller screen, so the
/// file holds what RomM Client has configured; the parts for other devices (the keyboard, another pad) are kept.
///
/// All the codes are ones PPSSPP wrote itself. Buttons are Android's key codes (XInput) or PPSSPP's own pad codes (a PlayStation pad's
/// Cross is <c>10-189</c>). A direction of an axis is 4000 plus twice the axis number, plus one for the negative direction, with Android's
/// axis numbers: X 0 and Y 1 for the left stick, Z 11 and RZ 14 for the right, 17 and 18 for the triggers. On XInput up is the positive
/// direction of the vertical axis (<c>An.Up = 20-4002</c>); on a PlayStation pad it is the negative (<c>An.Up = 10-4003</c>).
/// </summary>
public static class PpssppControls
{
    private const string Section = "ControlMapping";

    /// <summary>The slot of the PSP controller (see <see cref="PlatformControllers"/>) and the name PPSSPP gives that control.</summary>
    internal static readonly (string Slot, string Name)[] Slots =
    [
        ("cross", "Cross"), ("circle", "Circle"), ("square", "Square"), ("triangle", "Triangle"),
        ("l1", "L"), ("r1", "R"), ("select", "Select"), ("start", "Start"),
        ("up", "Up"), ("down", "Down"), ("left", "Left"), ("right", "Right"),
        ("ls_up", "An.Up"), ("ls_down", "An.Down"), ("ls_left", "An.Left"), ("ls_right", "An.Right"),
    ];

    /// <summary>Android's key code for a gamepad button (what an Xbox-style pad is read as), or null for a control that isn't one.</summary>
    internal static int? KeyCode(PadControl c) => c switch
    {
        PadControl.South => 96, PadControl.East => 97, PadControl.West => 99, PadControl.North => 100,
        PadControl.LeftShoulder => 102, PadControl.RightShoulder => 103,
        PadControl.LeftStick => 106, PadControl.RightStick => 107,
        PadControl.Start => 108, PadControl.Back => 109,
        PadControl.DPadUp => 19, PadControl.DPadDown => 20, PadControl.DPadLeft => 21, PadControl.DPadRight => 22,
        _ => null,
    };

    /// <summary>The code for one direction of a stick, or for a trigger, on XInput; or null for any other control.</summary>
    internal static int? AxisCode(PadControl c) => c switch
    {
        PadControl.LeftStickRight => 4000, PadControl.LeftStickLeft => 4001, PadControl.LeftStickUp => 4002, PadControl.LeftStickDown => 4003,
        PadControl.RightStickRight => 4022, PadControl.RightStickLeft => 4023, PadControl.RightStickUp => 4028, PadControl.RightStickDown => 4029,
        PadControl.LeftTrigger => 4034, PadControl.RightTrigger => 4036,
        _ => null,
    };

    /// <summary>The code PPSSPP is given for a control on an Xbox-style pad (XInput).</summary>
    internal static int? Code(PadControl c) => KeyCode(c) ?? AxisCode(c);

    /// <summary>The code for a control on a PlayStation pad (a generic pad, device 10), as PPSSPP wrote them for a DualShock 4; null for one it has none for.</summary>
    internal static int? PlayStationCode(PadControl c) => c switch
    {
        PadControl.North => 188, PadControl.South => 189, PadControl.East => 190, PadControl.West => 191,
        PadControl.LeftShoulder => 194, PadControl.RightShoulder => 195, PadControl.Back => 196, PadControl.Start => 197,
        PadControl.DPadUp => 19, PadControl.DPadDown => 20, PadControl.DPadLeft => 21, PadControl.DPadRight => 22,
        // the vertical axes run the other way from XInput's; the right stick is axes 11 (horizontal) and 12 (vertical) here, as PPSSPP wrote them for a DualShock 4
        PadControl.LeftStickRight => 4000, PadControl.LeftStickLeft => 4001, PadControl.LeftStickDown => 4002, PadControl.LeftStickUp => 4003,
        PadControl.RightStickRight => 4022, PadControl.RightStickLeft => 4023, PadControl.RightStickDown => 4024, PadControl.RightStickUp => 4025,
        PadControl.LeftTrigger => 4034, PadControl.RightTrigger => 4036,
        _ => null,
    };

    /// <summary>The device number PPSSPP gives the pad in use and its code for a control, or null when the pad isn't one it is set up for.</summary>
    internal static (int Device, Func<PadControl, int?> Code)? Target(GamepadInfo? pad) => pad?.Family switch
    {
        GamepadFamily.Xbox => (20, Code),
        GamepadFamily.PlayStation => (10, PlayStationCode),
        _ => null,
    };

    /// <summary>The line's value with the part for <paramref name="device"/> replaced by <paramref name="code"/> (the other devices' parts stay, after it).</summary>
    internal static string Merge(string? existing, int device, int code) =>
        string.Join(',', (existing ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => !p.StartsWith($"{device}-", StringComparison.Ordinal)).Prepend($"{device}-{code}"));

    /// <summary>Writes the pad in use's part of every PSP control into <c>controls.ini</c>. Nothing is done on Linux or for a pad PPSSPP isn't set up for here.</summary>
    public static void Apply(LaunchContext ctx, string file)
    {
        if (ctx.Host.IsLinux || Target(ctx.Gamepad) is not (int device, Func<PadControl, int?> code)) return;

        // Files an earlier version of the app kept beside it are no longer used.
        string dir = Path.GetDirectoryName(file)!;
        foreach (string? old in new[] { "controls.romm-base.ini", "controls.romm-written.ini", "controls.romm-work.ini" })
            if (File.Exists(Path.Combine(dir, old))) File.Delete(Path.Combine(dir, old));

        IniFile ini = new(file);
        ApplyToIni(ctx, ini, device, code);
        ini.Save();
    }

    /// <summary>
    /// Controls of PPSSPP's own that have a pad binding by default (and are not PSP controls), with the line it holds by default for a
    /// generic pad (device 10, from PPSSPP's file for a DualShock 4) and for XInput (device 20). If one of the pad's bindings is the one now
    /// given to a PSP control (the left trigger is Pause, the right trigger is Fast-forward and Analog speed), PPSSPP finds the two in
    /// conflict and ignores them both, so the binding is taken off the control that had it.
    /// </summary>
    private static readonly (string Name, string Generic, string XInput)[] Others =
    [
        ("Pause", "10-109,10-104,10-4034,1-111", "20-4034,1-111"),
        ("Fast-forward", "1-61", "20-4036,1-61"),
        ("Analog speed", "10-4036", ""),
    ];

    internal static void ApplyToIni(LaunchContext ctx, IniFile ini, int device, Func<PadControl, int?> code)
    {
        PlatformController controller = PlatformControllers.For("psp");
        HashSet<string> used = new();
        foreach ((string? slot, string? name) in Slots)
        {
            if (controller.Find(slot) is not { } standard) continue;
            PadControl chosen = ctx.Controls.TryGetValue(slot, out PadControl c) ? c : standard.Default;
            if (code(chosen) is not { } value) continue;                     // a control this kind of pad can't give: the line stays as it is
            ini.Set(Section, name, Merge(ini.Get(Section, name), device, value));
            used.Add($"{device}-{value}");
        }

        // Take the bindings now given to a PSP control off PPSSPP's own controls. A control that has no line has its default, so it
        // gets one (the default without the conflicting binding) when it has one to take off.
        foreach ((string? name, string? generic, string? xinput) in Others)
        {
            string? existing = ini.Get(Section, name);
            List<string> parts = (existing ?? (device == 20 ? xinput : generic)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            List<string> kept = parts.Where(p => !used.Contains(p)).ToList();
            if (kept.Count == parts.Count) continue;                         // nothing in conflict
            ini.Set(Section, name, string.Join(',', kept));
        }
    }
}
