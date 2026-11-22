using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RommClient.Api.Background;
using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

/// <summary>Tests for background job.</summary>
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
