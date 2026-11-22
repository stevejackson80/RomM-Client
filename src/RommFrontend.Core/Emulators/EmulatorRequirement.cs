namespace RommFrontend.Core.Emulators;

/// <summary>The emulator (and RetroArch core) that plays a platform, and whether it is installed yet.</summary>
public sealed record EmulatorRequirement(EmulatorDefinition Emulator, string PlatformSlug, string? Core, bool Installed);
