using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Reports;

/// <summary>One part of what goes with a problem report (the app's recent activity, an emulator's log, the controller's details...).</summary>
/// <param name="Heading">What it is, as the player sees it in the review.</param>
/// <param name="Text">The text.</param>
/// <param name="MaxChars">The most of it that is kept (the end of it, since the end of a log matters most).</param>
public sealed record ReportSection(string Heading, string Text, int MaxChars);

/// <summary>Gathers what goes with a problem report. Nothing here is sent: the player is shown all of it first.</summary>
public static class ReportAttachments
{
    // Together these stay inside ReportLimits.Details (32,000) with room for the headings.
    public const int ActivityChars = 6_000, OutputChars = 3_000, LogChars = 5_000, ControllerChars = 6_000, ErrorChars = 4_000;

    /// <param name="emulator">The emulator the problem is about, if the player chose one: its last output and log files are included.</param>
    /// <param name="installDir">Where that emulator is installed (where its log files are looked for).</param>
    /// <param name="pad">The controller in use, if any.</param>
    /// <param name="error">What the app showed, when the report starts from an error.</param>
    public static IReadOnlyList<ReportSection> Gather(
        ActivityLog activity, EmulatorLogs emulatorLogs, AppSettings settings, GamepadInfo? pad,
        EmulatorDefinition? emulator = null, string? installDir = null, string? error = null)
    {
        List<ReportSection> sections = new();
        if (!string.IsNullOrWhiteSpace(error)) sections.Add(new("What the app showed", error, ErrorChars));
        sections.Add(new("Controller", ControllerSummary.Text(pad, settings), ControllerChars));
        if (emulator is not null)
        {
            string output = emulatorLogs.LastOutput(emulator.Id);
            if (output.Length > 0) sections.Add(new($"{emulator.Name}: what it printed when it last closed", output, OutputChars));
            if (installDir is not null)
                foreach (EmulatorLogs.LogFile file in EmulatorLogs.Find(installDir, tailBytes: LogChars))
                    sections.Add(new($"{emulator.Name}: log file {file.Name}", file.Text, LogChars));
        }
        string recent = string.Join('\n', activity.Recent());
        if (recent.Length > 0) sections.Add(new("What the app has been doing recently", recent, ActivityChars));
        return sections;
    }
}
