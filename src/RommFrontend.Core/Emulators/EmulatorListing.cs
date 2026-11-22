namespace RommFrontend.Core.Emulators;

/// <summary>One emulator the program can play games with, as the player names it: a standalone emulator, or one RetroArch core.</summary>
/// <param name="Label">"Dolphin", "RetroArch · Genesis Plus GX".</param>
/// <param name="Emulator">The catalog entry that runs it (RetroArch for a core).</param>
/// <param name="Core">The libretro core (without extension) for a RetroArch entry; otherwise null.</param>
public sealed record EmulatorListing(string Label, EmulatorDefinition Emulator, string? Core = null);
