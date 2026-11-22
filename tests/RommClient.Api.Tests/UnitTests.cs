using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RommClient.Api.Background;
using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Api.Reports;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

public sealed class ReportTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   \n\t ", null)]
    [InlineData("  hello  ", "hello")]
    [InlineData("a\r\nb\rc", "a\nb\nc")]
    [InlineData("tab\there", "tab\there")]
    [InlineData("nul\0bell\a", "nulbell")]
    public void Text_is_cleaned(string? input, string? expected) => Assert.Equal(expected, ReportText.Clean(input));

    [Fact]
    public void The_tail_keeps_the_end_of_a_long_text()
    {
        Assert.Equal("short", ReportText.Tail("short", 100));
        string tail = ReportText.Tail("0123456789", 4)!;
        Assert.EndsWith("6789", tail);
        Assert.DoesNotContain("012345", tail);
    }

    [Theory]
    [InlineData("a@b.co", true)]
    [InlineData("first.last@sub.example.com", true)]
    [InlineData("nobody", false)]
    [InlineData("@example.com", false)]
    [InlineData("a@@b.co", false)]
    [InlineData("a b@c.co", false)]
    [InlineData("a@b", false)]
    [InlineData("a@b.", false)]
    public void An_email_address_is_recognised(string text, bool ok) => Assert.Equal(ok, ReportText.LooksLikeEmail(text));
}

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

public sealed class BackgroundJobTests : IDisposable
{
    private readonly ApiFactory _api = new();
    public void Dispose() => _api.Dispose();

    private static Report IssueReport(DateTime createdAt, ForwardStatus status = ForwardStatus.Pending, DateTime? next = null) => new()
    {
        Id = Guid.NewGuid(), Kind = ReportKind.Issue, CreatedAt = createdAt, AppVersion = "1", Title = "t", Message = "m", Forward = status, NextForwardAt = next,
    };

    private IssueForwardingService Forwarder() =>
        new(_api.Services.GetRequiredService<IServiceScopeFactory>(), _api.GitHub, _api.Clock, NullLogger<IssueForwardingService>.Instance);

    [Fact]
    public async Task A_waiting_issue_is_opened_when_GitHub_comes_back_and_not_before_its_time()
    {
        DateTime now = _api.Clock.GetUtcNow().UtcDateTime;
        await _api.WithDb(async db =>
        {
            db.Reports.Add(IssueReport(now.AddHours(-1), next: now.AddMinutes(10)));
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(0, await Forwarder().ForwardDueAsync(default));   // its time has not come
        Assert.Empty(_api.GitHub.Created);

        _api.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, await Forwarder().ForwardDueAsync(default));
        Assert.Single(_api.GitHub.Created);
        Report stored = await _api.WithDb(db => db.Reports.AsNoTracking().SingleAsync());
        Assert.Equal((ForwardStatus.Forwarded, 101), (stored.Forward, stored.IssueNumber));
    }

    [Fact]
    public async Task Each_failed_try_waits_longer_and_after_the_last_the_report_is_left_alone()
    {
        _api.GitHub.Failure = new GitHubException("down", retryable: true);
        await _api.WithDb(async db => { db.Reports.Add(IssueReport(_api.Clock.GetUtcNow().UtcDateTime)); await db.SaveChangesAsync(); return 0; });

        List<TimeSpan> waits = new();
        for (int i = 0; i < IssueForwarding.MaxAttempts; i++)
        {
            await Forwarder().ForwardDueAsync(default);
            Report r = await _api.WithDb(db => db.Reports.AsNoTracking().SingleAsync());
            if (r.Forward == ForwardStatus.Failed) break;
            waits.Add(r.NextForwardAt!.Value - _api.Clock.GetUtcNow().UtcDateTime);
            _api.Clock.Advance(waits[^1] + TimeSpan.FromSeconds(1));
        }

        Assert.Equal([2, 4, 8, 16], waits.Take(4).Select(w => (int)w.TotalMinutes));
        Assert.True(waits.Max() <= TimeSpan.FromHours(6));
        Report last = await _api.WithDb(db => db.Reports.AsNoTracking().SingleAsync());
        Assert.Equal((ForwardStatus.Failed, IssueForwarding.MaxAttempts), (last.Forward, last.ForwardAttempts));
    }

    [Fact]
    public async Task Without_a_GitHub_token_nothing_is_attempted()
    {
        _api.GitHub.Enabled = false;
        await _api.WithDb(async db => { db.Reports.Add(IssueReport(_api.Clock.GetUtcNow().UtcDateTime)); await db.SaveChangesAsync(); return 0; });
        Assert.Equal(0, await Forwarder().ForwardDueAsync(default));
        Assert.Empty(_api.GitHub.Created);
    }

    [Fact]
    public async Task Reports_older_than_the_retention_period_are_deleted_and_newer_ones_kept()
    {
        DateTime now = _api.Clock.GetUtcNow().UtcDateTime;
        await _api.WithDb(async db =>
        {
            db.Reports.Add(IssueReport(now.AddDays(-91), ForwardStatus.Forwarded));
            db.Reports.Add(IssueReport(now.AddDays(-89), ForwardStatus.Forwarded));
            await db.SaveChangesAsync();
            return 0;
        });

        RetentionService retention = new(_api.Services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new ReportOptions { RetentionDays = 90 }), _api.Clock, NullLogger<RetentionService>.Instance);
        Assert.Equal(1, await retention.PurgeAsync(default));
        Assert.Equal(1, await _api.WithDb(db => db.Reports.CountAsync()));

        RetentionService keepAll = new(_api.Services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new ReportOptions { RetentionDays = 0 }), _api.Clock, NullLogger<RetentionService>.Instance);
        _api.Clock.Advance(TimeSpan.FromDays(1000));
        Assert.Equal(0, await keepAll.PurgeAsync(default));   // 0 means keep everything
    }
}
