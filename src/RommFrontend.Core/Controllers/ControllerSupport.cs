namespace RommFrontend.Core.Controllers;

/// <summary>Which emulators use what the player sets on the controller screen.</summary>
public static class ControllerSupport
{
    private static readonly HashSet<string> Used = new(["retroarch", "duckstation", "pcsx2", "rpcs3", "dolphin", "azahar", "melonds", "xemu", "ppsspp", "xenia", "cemu"]);

    /// <summary>True when the emulator is set up from the player's controller choices (the others read the pad their own way).</summary>
    public static bool Uses(string emulatorId) => Used.Contains(emulatorId);
}
