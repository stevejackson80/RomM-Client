namespace RommFrontend.Core.Emulators;

/// <summary>The outcome for one game.</summary>
/// <param name="Available">Whether this emulator and system can do it at all.</param>
/// <param name="Enabled">Whether it will be used (never true when it isn't available).</param>
/// <param name="Source">Which level decided it.</param>
/// <param name="Note">What it does, or why it isn't available.</param>
public sealed record ResumeStatus(bool Available, bool Enabled, ResumeSource Source, string Note);
