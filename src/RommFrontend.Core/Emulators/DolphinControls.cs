namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for Dolphin's GameCube pad 1. Dolphin starts with no controller mapped, and the mapping needs the pad's own name,
/// which differs from pad to pad, so it is written from the controller the player is using. The bindings are the ones in
/// Dolphin's own "SDL Gamepad" profile; the control names (Button A, Left Y+, Trigger L...) are the same for XInput and SDL pads.
/// </summary>
public static class DolphinControls
{
    private const string Section = "GCPad1";

    /// <summary>The GameCube control and the pad control that drives it (from Dolphin's shipped GCPad profile "SDL Gamepad").</summary>
    internal static readonly (string Control, string Binding)[] Bindings =
    [
        ("Buttons/A", "`Button A`"), ("Buttons/B", "`Button B`"), ("Buttons/X", "`Button X`"), ("Buttons/Y", "`Button Y`"),
        ("Buttons/Z", "`Shoulder R`"), ("Buttons/Start", "`Start`"),
        ("Main Stick/Up", "`Left Y+`"), ("Main Stick/Down", "`Left Y-`"), ("Main Stick/Left", "`Left X-`"), ("Main Stick/Right", "`Left X+`"),
        ("Main Stick/Calibration", "100.00"),
        ("C-Stick/Up", "`Right Y+`"), ("C-Stick/Down", "`Right Y-`"), ("C-Stick/Left", "`Right X-`"), ("C-Stick/Right", "`Right X+`"),
        ("C-Stick/Calibration", "100.00"),
        ("Triggers/L", "`Trigger L`"), ("Triggers/R", "`Trigger R`"), ("Triggers/L-Analog", "`Trigger L`"), ("Triggers/R-Analog", "`Trigger R`"),
        ("D-Pad/Up", "`Pad N`"), ("D-Pad/Down", "`Pad S`"), ("D-Pad/Left", "`Pad W`"), ("D-Pad/Right", "`Pad E`"),
        ("Rumble/Motor", "`Motor L` | `Motor R`"),
    ];

    /// <summary>
    /// How Dolphin names the pad: Xbox-style pads on Windows go through XInput, everything else (and every pad on Linux)
    /// through SDL, by the name the system gives the pad.
    /// </summary>
    public static string DeviceFor(GamepadInfo pad, EmulatorHost host) =>
        !host.IsLinux && pad.Family == GamepadFamily.Xbox ? "XInput/0/Gamepad" : "SDL/0/" + pad.Name;

    /// <summary>Maps GameCube pad 1 to the connected controller. With no controller connected the file is left as it was.</summary>
    public static void Apply(LaunchContext ctx)
    {
        if (ctx.Gamepad is not { } pad) return;
        var ini = new IniFile(Path.Combine(ctx.InstallDir, "User", "Config", "GCPadNew.ini"));
        ini.Set(Section, "Device", DeviceFor(pad, ctx.Host));
        foreach (var (control, binding) in Bindings) ini.Set(Section, control, binding);
        ini.Save();
    }
}
