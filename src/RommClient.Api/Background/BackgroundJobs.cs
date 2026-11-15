using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RommClient.Api.Data;
using RommClient.Api.GitHub;

namespace RommClient.Api.Background;

public sealed class ReportOptions
{
    public const string Section = "Reports";

    /// <summary>Reports older than this are deleted (their issues on GitHub stay).</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>How many reports one address may send in one window.</summary>
    public int RateLimitPerWindow { get; set; } = 10;

    public int RateLimitWindowMinutes { get; set; } = 10;

    /// <summary>
    /// Believe the X-Forwarded-For header of a proxy in front of the API for the sender's address (needed for the rate limit to
    /// see the real sender behind a reverse proxy). Leave off when the API is reachable without one: it can then be faked.
    /// </summary>
    public bool TrustForwardedHeaders { get; set; }
}

/// <summary>Deletes reports once they are older than the retention period.</summary>
public sealed class RetentionService(IServiceScopeFactory scopes, IOptions<ReportOptions> options, TimeProvider clock, ILogger<RetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try { await PurgeAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Deleting old reports failed."); }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    internal async Task<int> PurgeAsync(CancellationToken ct)
    {
        var days = options.Value.RetentionDays;
        if (days <= 0) return 0;   // keep everything
        var cutoff = clock.GetUtcNow().AddDays(-days).UtcDateTime;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
        var removed = await db.Reports.Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
        if (removed > 0) logger.LogInformation("Deleted {Count} reports older than {Days} days.", removed, days);
        return removed;
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}

/// <summary>Opens issue reports on GitHub that could not be opened when they arrived (GitHub was down, or not set up yet).</summary>
public sealed class IssueForwardingService(IServiceScopeFactory scopes, IGitHubIssues github, TimeProvider clock, ILogger<IssueForwardingService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try { await ForwardDueAsync(stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Opening waiting issues failed."); }
            }
        }
        catch (OperationCanceledException) { }
    }

    internal async Task<int> ForwardDueAsync(CancellationToken ct)
    {
        if (!github.Enabled) return 0;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await db.Reports
            .Where(r => r.Forward == ForwardStatus.Pending && (r.NextForwardAt == null || r.NextForwardAt <= now))
            .OrderBy(r => r.CreatedAt).Take(10).ToListAsync(ct);

        foreach (var report in due) await IssueForwarding.TryAsync(github, report, clock, logger, ct);
        if (due.Count > 0) await db.SaveChangesAsync(ct);
        return due.Count(r => r.Forward == ForwardStatus.Forwarded);
    }
}
