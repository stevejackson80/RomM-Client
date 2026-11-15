using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Input;

/// <summary>What the controller screen needs to know about the gamepads: which are connected, and which controls are held right now.</summary>
internal interface IPadProbe
{
    /// <summary>The connected gamepads.</summary>
    IReadOnlyList<GamepadInfo> Attached { get; }

    /// <summary>The gamepad the player is using (the one that last gave a command), if any is connected.</summary>
    GamepadInfo? Active { get; }

    /// <summary>The controls of <paramref name="pad"/> that are held down at this moment.</summary>
    IReadOnlySet<PadControl> Pressed(GamepadInfo pad);

    /// <summary>
    /// While false, controller presses are not turned into navigation: the screen is reading the raw controls itself, so a
    /// press must not also move the highlight or go Back.
    /// </summary>
    bool NavigationEnabled { set; }
}

/// <summary>The probe when no controller support is available (or in tests with no pad).</summary>
internal sealed class NoPads : IPadProbe
{
    public IReadOnlyList<GamepadInfo> Attached => [];
    public GamepadInfo? Active => null;
    public IReadOnlySet<PadControl> Pressed(GamepadInfo pad) => new HashSet<PadControl>();
    public bool NavigationEnabled { set { } }
}
