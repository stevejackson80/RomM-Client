using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

/// <summary>Tests for issue body.</summary>
public sealed class IssueBodyTests
{
    private static Report Sample(string description = "d", string? steps = null, string? details = null, string? title = "Title") => new()
    {
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"), Kind = ReportKind.Issue, AppVersion = "0.8.3", Os = "Windows", Architecture = "X64",
        Title = title, Message = description, Steps = steps, Details = details, Contact = "private@example.com",
    };

    [Fact]
    public void The_issue_says_where_it_came_from_and_never_includes_the_contact_address()
    {
        string body = IssueBody.Build(Sample());
        Assert.Contains("version **0.8.3**", body);
        Assert.Contains("11111111-2222-3333-4444-555555555555", body);
        Assert.DoesNotContain("private@example.com", body);
    }

    [Fact]
    public void Mentions_issue_links_and_html_are_defused()
    {
        string body = IssueBody.Build(Sample("ping @steve and @org/team, fixes #5, <img src=x onerror=alert(1)>"));
        Assert.DoesNotContain("@steve", body, StringComparison.Ordinal);
        Assert.DoesNotContain("@org", body, StringComparison.Ordinal);
        Assert.Contains("@​steve", body, StringComparison.Ordinal);
        Assert.Contains("#​5", body, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", body);
        Assert.Contains("&lt;img", body);
    }

    [Fact]
    public void A_log_is_in_a_code_block_it_cannot_break_out_of()
    {
        string body = IssueBody.Build(Sample(details: "before\n```\n## not a heading\n```\nafter"));
        Assert.Contains("````text\n", body);                       // the fence is longer than the longest run inside the log
        Assert.EndsWith("````\n\n</details>\n", body.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Steps_and_log_appear_only_when_given()
    {
        string plain = IssueBody.Build(Sample());
        Assert.DoesNotContain("Steps to reproduce", plain);
        Assert.DoesNotContain("<details>", plain);
        Assert.Contains("## Steps to reproduce", IssueBody.Build(Sample(steps: "1. x")));
    }

    [Fact]
    public void The_title_is_one_line_and_not_too_long()
    {
        Assert.Equal("[Client] one two", IssueBody.Title(Sample(title: "one\ntwo")));
        string long_ = IssueBody.Title(Sample(title: new string('x', 500)));
        Assert.True(long_.Length <= "[Client] ".Length + IssueBody.MaxTitle);
        Assert.EndsWith("…", long_);
    }
}
