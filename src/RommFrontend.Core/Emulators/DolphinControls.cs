namespace RommFrontend.Core.Emulators;

/// <summary>
/// Controls for Dolphin's GameCube pad 1 and, for Wii games, Wii Remote 1 with a Nunchuk. Dolphin starts with no controller mapped, and the mapping needs the pad's own name,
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

    private const string WiimoteSection = "Wiimote1";

    /// <summary>
    /// Wii Remote + Nunchuk on a gamepad, using Dolphin's own control names (group/control as in its WiimoteNew.ini; the pad
    /// names are the same for XInput and SDL pads). A gamepad has no pointer, so the right stick moves the on-screen cursor
    /// (relative, like a mouse; clicking the stick recentres it), the left stick is the Nunchuk stick, and the shoulder
    /// buttons shake the Remote and Nunchuk.
    /// </summary>
    internal static readonly (string Control, string Binding)[] WiimoteBindings =
    [
        ("Buttons/A", "`Button A`"),                       // south
        ("Buttons/B", "`Trigger R` | `Button B`"),         // the Remote's trigger: right trigger or the east button
        ("Buttons/1", "`Button X`"), ("Buttons/2", "`Button Y`"),
        ("Buttons/-", "`Back`"), ("Buttons/+", "`Start`"), ("Buttons/Home", "`Guide`"),
        ("D-Pad/Up", "`Pad N`"), ("D-Pad/Down", "`Pad S`"), ("D-Pad/Left", "`Pad W`"), ("D-Pad/Right", "`Pad E`"),
        ("IR/Up", "`Right Y+`"), ("IR/Down", "`Right Y-`"), ("IR/Left", "`Right X-`"), ("IR/Right", "`Right X+`"),
        ("IR/Recenter", "`Thumb R`"), ("IR/Relative Input", "True"),
        ("Shake/X", "`Shoulder R`"), ("Shake/Y", "`Shoulder R`"), ("Shake/Z", "`Shoulder R`"),
        ("Extension", "Nunchuk"),
        ("Nunchuk/Stick/Up", "`Left Y+`"), ("Nunchuk/Stick/Down", "`Left Y-`"), ("Nunchuk/Stick/Left", "`Left X-`"), ("Nunchuk/Stick/Right", "`Left X+`"),
        ("Nunchuk/Buttons/C", "`Shoulder L`"), ("Nunchuk/Buttons/Z", "`Trigger L`"),
        ("Nunchuk/Shake/X", "`Thumb L`"), ("Nunchuk/Shake/Y", "`Thumb L`"), ("Nunchuk/Shake/Z", "`Thumb L`"),
        ("Rumble/Motor", "`Motor L` | `Motor R`"),
    ];

    private static bool IsWii(LaunchContext ctx) => PlatformCatalog.Canonical(ctx.PlatformSlug) == "wii";

    /// <summary>Maps Wii Remote 1 (emulated, with a Nunchuk) to the connected controller, for Wii games only.</summary>
    public static void ApplyWiimote(LaunchContext ctx)
    {
        if (!IsWii(ctx) || ctx.Gamepad is not { } pad) return;
        var ini = new IniFile(Path.Combine(ctx.InstallDir, "User", "Config", "WiimoteNew.ini"));
        ini.Set(WiimoteSection, "Source", "1");                         // 1 = an emulated Wii Remote (2 = a real one)
        ini.Set(WiimoteSection, "Device", DeviceFor(pad, ctx.Host));
        foreach (var (control, binding) in WiimoteBindings) ini.Set(WiimoteSection, control, binding);

        // The pointer: Dolphin points with the pad's motion sensors whenever "IMUIR" is enabled (its default), and otherwise
        // with the right stick above. Which one is the player's choice for each game. Left and right are the gyroscope's yaw,
        // always written so that switching back from a reversed setting puts them the right way round again.
        var motion = ctx.WiiPointer != WiiPointerMode.RightStick;
        var reversed = ctx.WiiPointer == WiiPointerMode.MotionReversed;
        ini.Set(WiimoteSection, "IMUIR/Enabled", motion ? "True" : "False");
        ini.Set(WiimoteSection, "IMUGyroscope/Yaw Left", reversed ? "`Gyro Yaw Right`" : "`Gyro Yaw Left`");
        ini.Set(WiimoteSection, "IMUGyroscope/Yaw Right", reversed ? "`Gyro Yaw Left`" : "`Gyro Yaw Right`");
        ini.Save();
    }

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
