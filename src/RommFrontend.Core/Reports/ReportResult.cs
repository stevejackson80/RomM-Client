namespace RommFrontend.Core.Reports;

/// <summary>What happened when a report was sent.</summary>
/// <param name="Ok">The service stored it.</param>
/// <param name="Reference">Its short reference (such as K7QM-2XDF), for the player to quote if they write in about it.</param>
/// <param name="Problem">When it was not sent: what to tell the player.</param>
public sealed record ReportResult(bool Ok, string? Reference, string? Problem)
{
    public static ReportResult Sent(string? reference) => new(true, reference, null);

    public static ReportResult Failed(string problem) => new(false, null, problem);
}
