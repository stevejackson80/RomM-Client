namespace RommFrontend.Core.Input;

/// <summary>
/// What a controller is doing right now, in terms that don't depend on the system's controller API: the buttons are named
/// by position (South is A on an Xbox pad and Cross on a PlayStation pad), and the stick is "up is positive".
/// </summary>
public readonly record struct PadState(
    bool Up = false, bool Down = false, bool Left = false, bool Right = false,
    bool South = false, bool East = false, bool West = false, bool North = false,
    bool Back = false, bool Start = false, bool LeftShoulder = false, bool RightShoulder = false,
    short StickX = 0, short StickY = 0, short RightTrigger = 0);
