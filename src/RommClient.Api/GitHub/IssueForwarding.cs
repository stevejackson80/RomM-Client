using RommClient.Api.Data;

namespace RommClient.Api.GitHub;

/// <summary>Opens an issue report as a GitHub issue and records how it went on the report itself.</summary>
public static class IssueForwarding
{
    /// <summary>After this many failed tries a report is left alone (it stays in the database).</summary>
    public const int MaxAttempts = 12;

    /// <summary>
    /// Tries once. On success the report holds the issue's number and address. On failure it is kept to be tried again later
    /// (a little longer each time), or marked failed when trying again would not help. Never throws for a GitHub problem.
    /// </summary>
    public static async Task TryAsync(IGitHubIssues github, Report report, TimeProvider clock, ILogger logger, CancellationToken ct)
    {
        if (report.Forward is not ForwardStatus.Pending || !github.Enabled) return;

        try
        {
            (int number, string? url) = await github.CreateAsync(IssueBody.Title(report), IssueBody.Build(report), ct);
            report.Forward = ForwardStatus.Forwarded;
            report.IssueNumber = number;
            report.IssueUrl = url;
            report.ForwardError = null;
            report.NextForwardAt = null;
        }
        catch (GitHubException ex)
        {
            report.ForwardAttempts++;
            report.ForwardError = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
            if (!ex.Retryable || report.ForwardAttempts >= MaxAttempts)
            {
                report.Forward = ForwardStatus.Failed;
                report.NextForwardAt = null;
            }
            else
            {
                report.NextForwardAt = clock.GetUtcNow().AddMinutes(Math.Min(Math.Pow(2, report.ForwardAttempts), 360)).UtcDateTime;
            }
            logger.LogWarning("Opening the GitHub issue for report {Id} failed (try {Attempt}): {Error}", report.Id, report.ForwardAttempts, ex.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Took too long: counts as a failed try, to be repeated.
            report.ForwardAttempts++;
            report.ForwardError = "GitHub took too long to answer.";
            report.NextForwardAt = clock.GetUtcNow().AddMinutes(Math.Min(Math.Pow(2, report.ForwardAttempts), 360)).UtcDateTime;
        }
    }
}
