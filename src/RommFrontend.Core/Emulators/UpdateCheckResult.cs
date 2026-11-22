namespace RommFrontend.Core.Emulators;

/// <summary>What looking for updates found: the ones that are newer, how many things were looked at, and how many could not be reached.</summary>
public sealed record UpdateCheckResult(IReadOnlyList<EmulatorUpdate> Updates, int Checked, int Failed);
