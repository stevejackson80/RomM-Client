namespace RommFrontend.Desktop.Input;

/// <summary>No controller support (SDL could not be loaded), or a test with no devices.</summary>
internal sealed class NoJoysticks : IJoystickSource
{
    public IReadOnlyList<JoystickEntry> Joysticks() => [];
    public IJoystickReader? Open(JoystickEntry joystick) => null;
    public bool NavigationEnabled { set { } }
    public string? ActiveGuid => null;
}
