namespace RommFrontend.Core.Emulators;

/// <summary>How a Wii game's pointer (the on-screen cursor the Wii Remote controls) is driven from a gamepad. Chosen per game.</summary>
public enum WiiPointerMode
{
    /// <summary>The right stick moves the cursor like a mouse. Works the same on every pad.</summary>
    RightStick,
    /// <summary>Moving the controller moves the cursor, like a real Wii Remote (needs a pad with motion sensors).</summary>
    Motion,
    /// <summary>The same, with left and right swapped, for a pad whose sensors report that way round.</summary>
    MotionReversed,
}
