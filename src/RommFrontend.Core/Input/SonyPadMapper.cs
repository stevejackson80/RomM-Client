namespace RommFrontend.Core.Input;

/// <summary>
/// Maps a PlayStation controller (DualShock 4 / DualSense) as reported by the Windows joystick API
/// (winmm) to navigation actions. These pads are not XInput devices, so they need their own path.
/// Pure and side-effect free so it can be unit tested.
/// </summary>
public static class SonyPadMapper
{
    public const ushort SonyVendorId = 0x054C;

    private const uint Neutral = 0xFFFF;      // POV value when the d-pad is released
    private const int Center = 32767;         // axes are 0..65535
    private const int Deadzone = 16000;

    // winmm button bits (0-based) for DS4/DualSense: 0 Square, 1 Cross, 2 Circle, 3 Triangle,
    // 4 L1, 5 R1, 6 L2, 7 R2, 8 Share/Create, 9 Options, 10 L3, 11 R3, 12 PS, 13 Touchpad.
    public static void Map(uint buttons, uint pov, uint x, uint y, ISet<InputAction> actions)
    {
        void If(bool c, InputAction a) { if (c) actions.Add(a); }
        bool Btn(int bit) => (buttons & (1u << bit)) != 0;

        If(Btn(1), InputAction.Accept);    // Cross
        If(Btn(2), InputAction.Back);      // Circle
        If(Btn(0), InputAction.Search);    // Square
        If(Btn(3), InputAction.Options);   // Triangle
        If(Btn(4), InputAction.PageLeft);  // L1
        If(Btn(5), InputAction.PageRight); // R1
        If(Btn(7), InputAction.Soundtrack); // R2
        If(Btn(9), InputAction.Menu);      // Options

        uint p = pov & 0xFFFF;
        if (p != Neutral)
        {
            double deg = p / 100.0; // hundredths of a degree, clockwise from up
            If(deg >= 315 || deg <= 45, InputAction.Up);
            If(deg is >= 45 and <= 135, InputAction.Right);
            If(deg is >= 135 and <= 225, InputAction.Down);
            If(deg is >= 225 and <= 315, InputAction.Left);
        }

        If((int)x < Center - Deadzone, InputAction.Left);
        If((int)x > Center + Deadzone, InputAction.Right);
        If((int)y < Center - Deadzone, InputAction.Up);   // Y axis grows downward
        If((int)y > Center + Deadzone, InputAction.Down);
    }
}
