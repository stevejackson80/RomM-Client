namespace RommFrontend.Core.Controllers;

/// <summary>Which emulators use what the player sets on the controller screen.</summary>
public static class ControllerSupport
{
    /// <summary>True when the emulator is set up from the player's controller choices: every emulator in the catalog is.</summary>
    public static bool Uses(string emulatorId) => Emulators.EmulatorCatalog.ById(emulatorId) is not null;
}
