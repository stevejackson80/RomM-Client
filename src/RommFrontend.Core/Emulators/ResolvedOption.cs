namespace RommFrontend.Core.Emulators;

/// <summary>An option as it stands for one game (or, with no game, for a platform).</summary>
/// <param name="Effective">What will be used, or null to leave it to the emulator.</param>
/// <param name="Source">Which level decided it.</param>
/// <param name="PlatformChoice">What the platform alone says (null = nothing).</param>
/// <param name="GameChoice">The game's own choice (null = it follows the platform).</param>
/// <param name="DefaultChoice">The emulator's own default, when known.</param>
public sealed record ResolvedOption(EmulatorOption Option, OptionChoice? Effective, OptionSource Source, OptionChoice? PlatformChoice, OptionChoice? GameChoice, OptionChoice? DefaultChoice = null);
