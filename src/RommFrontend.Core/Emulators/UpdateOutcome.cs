namespace RommFrontend.Core.Emulators;

/// <summary>How updating one emulator went: <see cref="Error"/> is null when it worked.</summary>
public sealed record UpdateOutcome(EmulatorUpdate Update, Exception? Error);
