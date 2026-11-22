namespace RommFrontend.Core.Controllers;

/// <summary>Who sets up the controller for a platform's emulator.</summary>
public enum ControllerMode
{
    /// <summary>The emulator reads the controller itself, with whatever input settings it has (the player can change them in the emulator). The default.</summary>
    EmulatorOwn,
    /// <summary>The app maps the controller to the console's controls from the pad it detects, and the player can remap each control.</summary>
    Custom,
}
