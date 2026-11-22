namespace RommFrontend.Core.Emulators;

/// <summary>A choice that is valid for a platform on this system, with what the player sees.</summary>
/// <param name="Label">"Dolphin" or "RetroArch · PicoDrive".</param>
/// <param name="IsDefault">The one used when nothing is chosen.</param>
public sealed record EmulatorChoiceInfo(EmulatorChoice Choice, EmulatorDefinition Emulator, string Label, bool IsDefault);
