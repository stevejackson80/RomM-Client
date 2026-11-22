namespace RommFrontend.Core.Controllers;

/// <summary>The words for the two <see cref="ControllerMode"/>s.</summary>
public static class ControllerModes
{
    public static string Label(ControllerMode mode) => mode == ControllerMode.Custom ? "Custom" : "Emulator's own";

    public static string Explain(ControllerMode mode) => mode == ControllerMode.Custom
        ? "RomM Client sets the emulator up for the controller you are using, and you can change what each control does."
        : "The emulator reads your controller itself. Set it up in the emulator's own input settings; RomM Client does not touch them.";

    /// <summary>The line shown the first time a game on a platform starts with the emulator's own controls.</summary>
    public static string FirstLaunchText(string emulator, string platform) =>
        $"{platform} games are using {emulator}'s own controller settings.\n\n" +
        $"If the controls are not right, open {emulator}'s own input settings to check them (its Options or Settings), " +
        "or open this platform's options here and choose Custom: RomM Client then sets up your controller and lets you remap the controls.";
}
