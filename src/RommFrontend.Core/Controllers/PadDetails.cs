namespace RommFrontend.Core.Controllers;

/// <summary>What a joystick is, as far as SDL can say: enough to work out what a device really is when a player reports a problem with it.</summary>
/// <param name="Name">The name the system gives it.</param>
/// <param name="Guid">SDL's identifier for it (32 hex digits): its bus, USB ids, version and name, so two different devices rarely share one.</param>
/// <param name="IsGamepad">Whether SDL has a mapping that turns its raw buttons into a standard gamepad's.</param>
/// <param name="GamepadType">What SDL thinks it is (Xbox 360, PS4, Switch Pro, standard...); empty when it is not a gamepad.</param>
/// <param name="JoystickIndex">Its place in the list of every joystick (flight sticks and virtual joysticks count).</param>
/// <param name="Mapping">SDL's mapping line for it; empty when there is none.</param>
/// <param name="Known">What the controller database says it is; null when it is not in the database.</param>
public sealed record PadDetails(
    string Name, string Guid, int VendorId, int ProductId, int ProductVersion, bool IsGamepad, string GamepadType,
    int JoystickIndex, int Buttons, int Axes, int Hats, string Mapping, string SdlVersion, KnownController? Known = null)
{
    /// <summary>The database's name for the device (with the system's after it when different), or the system's name.</summary>
    public string DisplayName => ControllerDb.DisplayName(Name, Guid);
}
