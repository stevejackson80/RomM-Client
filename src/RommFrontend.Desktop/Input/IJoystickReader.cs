using RommFrontend.Core.Controllers;

namespace RommFrontend.Desktop.Input;

/// <summary>Reads one joystick completely: every raw button, axis and hat, and the gamepad controls too when SDL knows it as a gamepad.</summary>
internal interface IJoystickReader : IDisposable
{
    PadDetails Details { get; }

    PadSnapshot Read();
}
