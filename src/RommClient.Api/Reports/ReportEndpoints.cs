using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using RommClient.Api.Data;
using RommClient.Api.GitHub;
using RommClient.Contracts;

namespace RommClient.Api.Reports;

/// <summary>
/// The endpoints the app (and the website) send reports to. They are public and take no login, so they are kept small and
/// strict: a rate limit per sender, a size limit, every field checked, and nothing is ever returned except the report's own
/// reference. Nothing here can read a report back.
/// </summary>
public static class ReportEndpoints
{
    public const string RateLimitPolicy = "reports";

    /// <summary>How long a report waits for GitHub before answering anyway (the issue is then opened in the background).</summary>
    private static readonly TimeSpan GitHubWait = TimeSpan.FromSeconds(8);

    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/reports").RequireRateLimiting(RateLimitPolicy);

        group.MapPost("/errors", (ErrorReport? body, ReportMapper mapper, ReportsDb db, IGitHubIssues github, TimeProvider clock, ILoggerFactory logs, CancellationToken ct) =>
            Store(mapper.Map(body), db, github, clock, logs, ct));

        group.MapPost("/feedback", (FeedbackReport? body, ReportMapper mapper, ReportsDb db, IGitHubIssues github, TimeProvider clock, ILoggerFactory logs, CancellationToken ct) =>
            Store(mapper.Map(body), db, github, clock, logs, ct));

        group.MapPost("/issues", (IssueReport? body, ReportMapper mapper, ReportsDb db, IGitHubIssues github, TimeProvider clock, ILoggerFactory logs, CancellationToken ct) =>
            Store(mapper.Map(body), db, github, clock, logs, ct));

        return app;
    }

    private static async Task<IResult> Store(ReportMapper.Result result, ReportsDb db, IGitHubIssues github, TimeProvider clock, ILoggerFactory logs, CancellationToken ct)
    {
        if (result.Report is not { } report)
            return Results.ValidationProblem(result.Errors.ToDictionary(e => e.Key, e => e.Value), title: "The report could not be accepted.");

        // A reference is one of about a trillion, so a clash is very unlikely; if one happens it is made again. This comes before the
        // GitHub issue is opened, since the issue quotes the reference.
        for (int attempt = 0; attempt < 5 && await db.Reports.AnyAsync(r => r.Reference == report.Reference, ct); attempt++)
            report.Reference = ReportReference.New();

        if (report.Forward == ForwardStatus.Pending)
        {
            // Open the GitHub issue now if it is quick, so the answer can say where it is; if not, a background job keeps trying.
            using (CancellationTokenSource wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                wait.CancelAfter(GitHubWait);
                await IssueForwarding.TryAsync(github, report, clock, logs.CreateLogger("RommClient.Api.IssueForwarding"), wait.Token);
            }
        }

        await SaveAsync(db, report, ct);
        return Results.Json(new ReportReceipt(report.Id, report.IssueUrl, report.Reference), ReportJson.Default.ReportReceipt, statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// Stores the report. The save is retried if the connection drops (ReportsDatabase); if it drops after the row was written but
    /// before PostgreSQL said so, the retry clashes with that same row. The report is stored then, so that counts as saved, and the
    /// sender is not told it failed (and does not send it again, opening a second GitHub issue).
    /// </summary>
    internal static async Task SaveAsync(ReportsDb db, Report report, CancellationToken ct)
    {
        db.Reports.Add(report);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            bool stored;
            try
            {
                stored = await IsStoredAsync(db, report.Id, ct);
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                stored = false;   // the database is still away: the save's own failure is the one to report
            }
            if (!stored) throw;
            db.ChangeTracker.Clear();
        }
    }

    /// <summary>Whether a report with this id is in the database (asked of the database, not the context's own copy).</summary>
    private static Task<bool> IsStoredAsync(ReportsDb db, Guid id, CancellationToken ct) =>
        db.Reports.AsNoTracking().AnyAsync(r => r.Id == id, ct);
}
