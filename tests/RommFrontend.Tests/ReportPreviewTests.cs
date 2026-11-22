using RommClient.Contracts;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Updates;

namespace RommFrontend.Tests;

/// <summary>Tests for report preview.</summary>
public sealed class ReportPreviewTests
{
    private static readonly ClientInfo Client = new() { AppVersion = "0.8.3", Os = "Windows 11", Architecture = "X64" };

    private static string Text(IReadOnlyList<NoteBlock> blocks) => string.Join("\n", blocks.Select(b => b.Text));

    [Fact]
    public void An_error_report_shows_every_field_that_is_sent_and_leaves_out_the_empty_ones()
    {
        string text = Text(ReportPreview.For(new ErrorReport { Client = Client, Title = "RPCS3 closed unexpectedly", Message = "It exited with code 1.", Platform = "PlayStation 3", Emulator = "RPCS3", Details = "log tail" }));
        Assert.Contains("Nothing is sent until you choose Send", text);
        Assert.Contains("0.8.3", text);
        Assert.Contains("Windows 11, X64", text);
        Assert.Contains("RPCS3 closed unexpectedly", text);
        Assert.Contains("It exited with code 1.", text);
        Assert.Contains("PlayStation 3", text);
        Assert.Contains("log tail", text);
        Assert.DoesNotContain("Your note", text);   // none given
    }

    [Fact]
    public void Feedback_says_the_email_is_private_and_a_problem_report_says_where_it_also_goes()
    {
        string feedback = Text(ReportPreview.For(new FeedbackReport { Client = Client, Rating = 4, Message = "Nice", Contact = "me@example.com" }));
        Assert.Contains("4 out of 5", feedback);
        Assert.Contains("kept private", feedback);

        string issue = Text(ReportPreview.For(new IssueReport { Client = Client, Title = "t", Description = "d", Contact = "me@example.com" }));
        Assert.Contains("not put in the issue", issue);
        Assert.Contains("private issue tracker", issue);
    }
}
