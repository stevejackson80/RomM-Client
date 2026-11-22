namespace RommFrontend.Core.Emulators;

/// <summary>What was found out about why an emulator stopped.</summary>
/// <param name="Reason">A sentence or two in plain words when the cause is known (null when it is not).</param>
/// <param name="Output">The lines the emulator printed, or that it wrote in its log, which point at the cause.</param>
public sealed record FailureFinding(string? Reason, string Output);
