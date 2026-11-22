namespace RommFrontend.Core.Reports;

/// <summary>One part of the app a problem can be in, as offered on the first step of reporting one.</summary>
/// <param name="Title">What the player picks (and what the report says).</param>
/// <param name="Hint">A few words of what belongs there.</param>
/// <param name="NeedsEmulator">The player is asked which emulator (the next step), and that emulator's log is attached.</param>
public sealed record ReportArea(string Title, string Hint, bool NeedsEmulator = false);
