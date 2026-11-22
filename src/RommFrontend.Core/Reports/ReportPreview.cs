using RommClient.Contracts;
using RommFrontend.Core.Updates;

namespace RommFrontend.Core.Reports;

/// <summary>
/// What a report contains, as the player is shown it before choosing to send. It lists every field that will go, with the
/// text exactly as it will be sent.
/// </summary>
public static class ReportPreview
{
    private const string Intro =
        "Nothing is sent until you choose Send. This is everything that will go. Your server address, user names, folders and " +
        "passwords have been taken out of the text.";

    public static IReadOnlyList<NoteBlock> For(ErrorReport r)
    {
        List<NoteBlock> blocks = Start("Error report", r.Client);
        Field(blocks, "Title", r.Title);
        Field(blocks, "What the app said", r.Message);
        Field(blocks, "Platform", r.Platform);
        Field(blocks, "Emulator", r.Emulator);
        Field(blocks, "Technical details", r.Details);
        Field(blocks, "Your note", r.Note);
        return blocks;
    }

    public static IReadOnlyList<NoteBlock> For(FeedbackReport r)
    {
        List<NoteBlock> blocks = Start("Feedback", r.Client);
        Field(blocks, "Rating", r.Rating is { } stars ? $"{stars} out of 5" : null);
        Field(blocks, "Your message", r.Message);
        Field(blocks, "Email, so we can reply (kept private)", r.Contact);
        return blocks;
    }

    /// <param name="controller">The report is a controller test: its details are what the test saw, not the app's recent events.</param>
    public static IReadOnlyList<NoteBlock> For(IssueReport r, bool controller = false)
    {
        List<NoteBlock> blocks = Start(controller ? "Controller report" : "Problem report", r.Client);
        Field(blocks, "Title", r.Title);
        if (r.Area is not null)
        {
            // made with the reporting wizard: where it is, and what was gathered
            Field(blocks, "Problem area", r.Area);
            Field(blocks, "Emulator", r.Emulator);
            Field(blocks, "Platform", r.Platform);
            Field(blocks, "Steps to repeat it", r.StepsToReproduce);
            Field(blocks, "Logs and details (your controller, the emulator's log, what the app has been doing)", r.Details);
        }
        else
        {
            Field(blocks, controller ? "What is wrong with it" : "What happened", r.Description);
            Field(blocks, "Steps to repeat it", r.StepsToReproduce);
            Field(blocks, controller ? "The device and what the test saw" : "What the app has been doing recently", r.Details);
        }
        Field(blocks, "Email, so we can reply (kept private, not put in the issue)", r.Contact);
        blocks.Add(new(NoteKind.Paragraph, "A problem report is also opened as an issue in the project's private issue tracker."));
        return blocks;
    }

    private static List<NoteBlock> Start(string what, ClientInfo client)
    {
        List<NoteBlock> blocks = new() { new(NoteKind.Paragraph, Intro) };
        Field(blocks, "Kind", what);
        Field(blocks, "App version", client.AppVersion);
        Field(blocks, "System", string.Join(", ", new[] { client.Os, client.Architecture }.Where(s => !string.IsNullOrWhiteSpace(s))));
        return blocks;
    }

    private static void Field(List<NoteBlock> blocks, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        blocks.Add(new(NoteKind.Subheading, name));
        blocks.Add(new(NoteKind.Paragraph, value));
    }
}
