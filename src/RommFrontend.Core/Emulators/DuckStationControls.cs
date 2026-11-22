using RommFrontend.Core.Controllers;
namespace RommFrontend.Core.Emulators;

/// <summary>
/// Default controls for DuckStation. Its first-run wizard is what normally maps the pad, and this app skips the wizard, so
/// without this the game starts with no working controls. Every PC gamepad DuckStation recognises (Xbox, DualShock,
/// DualSense, Switch Pro...) is read through SDL and uses the same names, so one set of bindings covers them all.
/// </summary>
public static class DuckStationControls
{
    private const string Section = "Pad1";

    /// <summary>The PlayStation control, then the SDL control that drives it (with {0} standing for the pad number).</summary>
    internal static readonly (string Control, string Sdl)[] PadMap =
    [
        ("Up", "DPadUp"), ("Right", "DPadRight"), ("Down", "DPadDown"), ("Left", "DPadLeft"),
        ("Triangle", "Y"), ("Circle", "B"), ("Cross", "A"), ("Square", "X"),
        ("Select", "Back"), ("Start", "Start"), ("Analog", "Guide"),
        ("L1", "LeftShoulder"), ("R1", "RightShoulder"), ("L2", "+LeftTrigger"), ("R2", "+RightTrigger"),
        ("L3", "LeftStick"), ("R3", "RightStick"),
        ("LLeft", "-LeftX"), ("LRight", "+LeftX"), ("LDown", "+LeftY"), ("LUp", "-LeftY"),
        ("RLeft", "-RightX"), ("RRight", "+RightX"), ("RDown", "+RightY"), ("RUp", "-RightY"),
        ("LargeMotor", "LargeMotor"), ("SmallMotor", "SmallMotor"),
    ];

    private static readonly (string Control, string Key)[] KeyboardMap =
    [
        ("Up", "Up"), ("Right", "Right"), ("Down", "Down"), ("Left", "Left"),
        ("Triangle", "S"), ("Circle", "C"), ("Cross", "X"), ("Square", "Z"),
        ("Select", "Backspace"), ("Start", "Return"),
        ("L1", "Q"), ("R1", "E"), ("L2", "1"), ("R2", "3"),
    ];

    /// <summary>The slot of the platform's controller (see <see cref="Controllers.PlatformControllers"/>) to the DuckStation control it is.</summary>
    private static readonly (string Slot, string Control)[] SlotMap =
    [
        ("up", "Up"), ("right", "Right"), ("down", "Down"), ("left", "Left"),
        ("triangle", "Triangle"), ("circle", "Circle"), ("cross", "Cross"), ("square", "Square"),
        ("select", "Select"), ("start", "Start"), ("analog", "Analog"),
        ("l1", "L1"), ("r1", "R1"), ("l2", "L2"), ("r2", "R2"), ("l3", "L3"), ("r3", "R3"),
        ("ls_left", "LLeft"), ("ls_right", "LRight"), ("ls_down", "LDown"), ("ls_up", "LUp"),
        ("rs_left", "RLeft"), ("rs_right", "RRight"), ("rs_down", "RDown"), ("rs_up", "RUp"),
    ];

    /// <summary>
    /// Writes the controls the player chose on the controller screen for this pad, in place of the pad's bindings for them (a
    /// keyboard binding stays). Only the controls they changed are written, so the rest stay as they were; when they have put
    /// everything back to the defaults since the last game, every control is written again so the old choice doesn't stay.
    /// Used for DuckStation (<c>psx</c>) and PCSX2 (<c>ps2</c>), which read pads the same way.
    /// </summary>
    public static void ApplyChoices(IniFile ini, LaunchContext ctx, string platform = "psx")
    {
        if (!ctx.ControlsCustomised && !ctx.ControlsRestore) return;
        PlatformController controller = Controllers.PlatformControllers.For(platform);
        foreach ((string? slot, string? control) in SlotMap)
        {
            if (!ctx.Controls.TryGetValue(slot, out PadControl chosen) || controller.Find(slot) is not { } standard) continue;
            if (!ctx.ControlsRestore && standard.Default == chosen) continue;
            ini.RemoveValues(Section, control, "SDL-");
            for (int pad = 0; pad < PadsBound; pad++) ini.Append(Section, control, $"SDL-{pad}/{chosen.DuckStation()}");
        }
    }

    /// <summary>The first two gamepads are bound, so it still works if the pad you use is not number one (a flight stick or vJoy can take that spot).</summary>
    private const int PadsBound = 2;

    /// <summary>
    /// Writes the controls for player 1 unless the player has already set some up in DuckStation (then it is left alone).
    /// </summary>
    public static void Apply(IniFile ini)
    {
        ini.Set("InputSources", "SDL", "true");
        if (ini.Get(Section, "Cross") is not null) return; // already configured (by the player, or by an earlier launch)

        ini.Set(Section, "Type", "AnalogController");
        foreach ((string? control, string? sdl) in PadMap)
        {
            List<string> bindings = new();
            for (int pad = 0; pad < PadsBound; pad++) bindings.Add($"SDL-{pad}/{sdl}");
            bindings.AddRange(KeyboardMap.Where(k => k.Control == control).Select(k => $"Keyboard/{k.Key}"));

            ini.Set(Section, control, bindings[0]);
            foreach (string? extra in bindings.Skip(1)) ini.Append(Section, control, extra); // several bindings for one control are repeated lines
        }
    }
}
