namespace RommFrontend.Core.Emulators;

/// <summary>One way an option can be set: the command-line arguments it adds and/or the values it writes into the emulator's settings file.</summary>
/// <param name="Value">The short id stored in the settings ("on", "2x", ...).</param>
/// <param name="Label">What the player sees.</param>
/// <param name="Arguments">What is added to the emulator's command line (may be empty).</param>
/// <param name="WindowsOnly">The choice only exists on Windows (for example the Direct3D video backends).</param>
/// <param name="Config">Values written into the emulator's settings file before it starts (for settings that have no command-line switch).</param>
public sealed record OptionChoice(string Value, string Label, string Arguments, bool WindowsOnly = false, IReadOnlyList<ConfigWrite>? Config = null);
