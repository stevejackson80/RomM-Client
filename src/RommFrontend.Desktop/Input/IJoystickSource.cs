namespace RommFrontend.Desktop.Input;

/// <summary>What the controller test needs: every joystick, a way to read one, and a way to stop presses from also being commands.</summary>
internal interface IJoystickSource
{
    IReadOnlyList<JoystickEntry> Joysticks();

    IJoystickReader? Open(JoystickEntry joystick);

    /// <summary>While false, controller presses are not turned into navigation, so a test can see every button (including Back).</summary>
    bool NavigationEnabled { set; }

    /// <summary>The GUID of the pad the player is using, to start the test on it.</summary>
    string? ActiveGuid { get; }
}
