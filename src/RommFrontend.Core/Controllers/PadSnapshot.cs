namespace RommFrontend.Core.Controllers;

/// <summary>One look at a joystick: the gamepad controls held down, the six gamepad axes, and every raw button, axis and hat.</summary>
public sealed record PadSnapshot(IReadOnlySet<PadControl> Controls, IReadOnlyList<short> GamepadAxes, IReadOnlyList<bool> Buttons, IReadOnlyList<short> Axes, IReadOnlyList<byte> Hats)
{
    public static readonly PadSnapshot Empty = new(new HashSet<PadControl>(), [], [], [], []);
}
