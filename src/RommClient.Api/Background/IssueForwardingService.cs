using Microsoft.EntityFrameworkCore;
using RommClient.Api.Data;
using RommClient.Api.GitHub;

namespace RommClient.Api.Background;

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
