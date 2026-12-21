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

        // Retried if the connection drops (ReportsDatabase). If it drops after the row is written but before PostgreSQL says so, the
        // retry clashes with that row and the sender is told it failed: rare, and no worse than before retries, when any drop failed.
        db.Reports.Add(report);
        await db.SaveChangesAsync(ct);
        return Results.Json(new ReportReceipt(report.Id, report.IssueUrl, report.Reference), ReportJson.Default.ReportReceipt, statusCode: StatusCodes.Status201Created);
    }
}
