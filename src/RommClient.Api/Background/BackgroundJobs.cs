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
        using (PeriodicTimer timer = new(TimeSpan.FromHours(6)))
        {
            do
            {
                try { await PurgeAsync(stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Deleting old reports failed."); }
            }
            while (await WaitAsync(timer, stoppingToken));
        }
    }

    internal async Task<int> PurgeAsync(CancellationToken ct)
    {
        int days = options.Value.RetentionDays;
        if (days <= 0) return 0;   // keep everything
        DateTime cutoff = clock.GetUtcNow().AddDays(-days).UtcDateTime;
        using (IServiceScope scope = scopes.CreateScope())
        {
            ReportsDb db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
            int removed = await db.Reports.Where(r => r.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
            if (removed > 0) logger.LogInformation("Deleted {Count} reports older than {Days} days.", removed, days);
            return removed;
        }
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
        using (PeriodicTimer timer = new(TimeSpan.FromMinutes(1)))
        {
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
    }

    internal async Task<int> ForwardDueAsync(CancellationToken ct)
    {
        if (!github.Enabled) return 0;
        using (IServiceScope scope = scopes.CreateScope())
        {
            ReportsDb db = scope.ServiceProvider.GetRequiredService<ReportsDb>();
            DateTime now = clock.GetUtcNow().UtcDateTime;
            List<Report> due = await db.Reports
                .Where(r => r.Forward == ForwardStatus.Pending && (r.NextForwardAt == null || r.NextForwardAt <= now))
                .OrderBy(r => r.CreatedAt).Take(10).ToListAsync(ct);

            foreach (Report? report in due) await IssueForwarding.TryAsync(github, report, clock, logger, ct);
            if (due.Count > 0) await db.SaveChangesAsync(ct);
            return due.Count(r => r.Forward == ForwardStatus.Forwarded);
        }
    }
}
