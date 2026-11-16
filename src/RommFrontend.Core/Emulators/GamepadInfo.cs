namespace RommFrontend.Core.Emulators;

/// <summary>The kind of controller, as far as choosing an emulator's input driver goes.</summary>
public enum GamepadFamily { Other, Xbox, PlayStation }

/// <summary>The controller the player is using, so an emulator can be set up to read it.</summary>
/// <param name="Name">The name the system reports for it (for example "Xbox Series X Controller").</param>
/// <param name="VendorId">The USB vendor id, or 0 if unknown.</param>
/// <param name="ProductId">The USB product id, or 0 if unknown.</param>
/// <param name="Guid">SDL's GUID for the pad (32 hex digits), which some emulators key a pad's settings by; empty if unknown.</param>
/// <param name="Mapping">SDL's mapping line for the pad, which can be rewritten to move its controls (see <c>SdlMappingRemap</c>); empty if unknown.</param>
/// <param name="JoystickIndex">The pad's place in the list of all joysticks (virtual ones and flight sticks count), which melonDS identifies a pad by; -1 if unknown.</param>
public sealed record GamepadInfo(string Name, GamepadFamily Family, int VendorId = 0, int ProductId = 0, string Guid = "", string Mapping = "", int JoystickIndex = -1)
{
    /// <summary>
    /// What identifies this model of pad when its controls are stored: its USB ids, or its name when it has none. The same model
    /// shares one set of choices, and unplugging it or using another port does not lose them.
    /// </summary>
    public string Key => VendorId != 0 || ProductId != 0 ? $"{VendorId:x4}:{ProductId:x4}" : Name;
}
