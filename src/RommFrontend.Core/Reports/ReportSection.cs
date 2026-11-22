namespace RommFrontend.Core.Reports;

/// <summary>One part of what goes with a problem report (the app's recent activity, an emulator's log, the controller's details...).</summary>
/// <param name="Heading">What it is, as the player sees it in the review.</param>
/// <param name="Text">The text.</param>
/// <param name="MaxChars">The most of it that is kept (the end of it, since the end of a log matters most).</param>
public sealed record ReportSection(string Heading, string Text, int MaxChars);
