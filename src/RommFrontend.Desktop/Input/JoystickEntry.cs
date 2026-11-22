using RommFrontend.Core.Controllers;

namespace RommFrontend.Desktop.Input;

/// <summary>A joystick connected to the computer, whether or not SDL knows it as a gamepad.</summary>
internal sealed record JoystickEntry(uint Id, int Index, string Name, string Guid, int VendorId, int ProductId, bool IsGamepad)
{
    public string Title => $"{ControllerDb.DisplayName(Name, Guid)}  ({VendorId:x4}:{ProductId:x4}){(IsGamepad ? "" : "  not a gamepad to SDL")}";
}
