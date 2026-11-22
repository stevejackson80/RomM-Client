using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RommClient.Api.Data;

namespace RommClient.Api.Background;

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
