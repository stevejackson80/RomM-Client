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
/// <param name="NintendoType">Whether SDL says it is a Nintendo pad (Switch Pro, Joy-Con).</param>
/// <param name="FromDatabase">SDL did not know this pad as a gamepad: the app gave it its mapping from the controller database (the emulators it starts are told too).</param>
/// <param name="StyleChoice">The way of labelling its buttons the player chose for it (Xbox, PlayStation or Nintendo), or null for Auto.</param>
public sealed record GamepadInfo(string Name, GamepadFamily Family, int VendorId = 0, int ProductId = 0, string Guid = "", string Mapping = "", int JoystickIndex = -1, bool NintendoType = false, bool FromDatabase = false, Input.InputSource? StyleChoice = null)
{
    /// <summary>How its buttons are labelled, for drawing them: what the player chose, else what <see cref="AutoGlyphs"/> works out.</summary>
    public Input.InputSource Glyphs => StyleChoice ?? AutoGlyphs;

    /// <summary>The labelling worked out from the pad itself (see <see cref="Controllers.PadGlyphs"/>), whatever the player chose.</summary>
    public Input.InputSource AutoGlyphs => Controllers.PadGlyphs.StyleOf(Family == GamepadFamily.PlayStation, NintendoType, VendorId, ProductId, DisplayName, Name);

    /// <summary>
    /// What identifies this model of pad when its controls are stored: its USB ids, or its name when it has none. The same model
    /// shares one set of choices, and unplugging it or using another port does not lose them.
    /// </summary>
    public string DisplayName => Controllers.ControllerDb.DisplayName(Name, Guid);

    public string Key => VendorId != 0 || ProductId != 0 ? $"{VendorId:x4}:{ProductId:x4}" : Name;
}
