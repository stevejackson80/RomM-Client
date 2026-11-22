using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Input;

/// <summary>The probe when no controller support is available (or in tests with no pad).</summary>
internal sealed class NoPads : IPadProbe
{
    public IReadOnlyList<GamepadInfo> Attached => [];
    public GamepadInfo? Active => null;
    public IReadOnlySet<PadControl> Pressed(GamepadInfo pad) => new HashSet<PadControl>();
    public bool NavigationEnabled { set { } }
}
