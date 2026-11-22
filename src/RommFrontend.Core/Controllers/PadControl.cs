namespace RommFrontend.Core.Controllers;

/// <summary>
/// A physical control on a gamepad, named by where it is rather than what is printed on it (SDL's gamepad layout, which every
/// pad SDL recognises is translated to: south is Xbox A, PlayStation Cross, Switch B).
/// </summary>
public enum PadControl
{
    South, East, West, North,
    Back, Guide, Start,
    LeftStick, RightStick,
    LeftShoulder, RightShoulder,
    DPadUp, DPadDown, DPadLeft, DPadRight,
    LeftTrigger, RightTrigger,
    LeftStickUp, LeftStickDown, LeftStickLeft, LeftStickRight,
    RightStickUp, RightStickDown, RightStickLeft, RightStickRight,
}
