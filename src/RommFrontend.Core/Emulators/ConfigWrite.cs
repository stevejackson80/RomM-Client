namespace RommFrontend.Core.Emulators;

/// <summary>One value written into the emulator's settings file (see <see cref="OptionChoice.Config"/>).</summary>
/// <param name="Section">The section (or top-level key) the setting lives under; empty for a file without sections.</param>
public sealed record ConfigWrite(string Section, string Key, string Value);
