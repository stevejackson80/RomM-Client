namespace RommClient.Api.Data;

/// <summary>Where a report that is also opened as a GitHub issue has got to.</summary>
public enum ForwardStatus
{
    /// <summary>Only issue reports are forwarded.</summary>
    NotApplicable = 0,

    /// <summary>Waiting to be opened on GitHub (or being retried).</summary>
    Pending = 1,

    /// <summary>Opened on GitHub: see <see cref="Report.IssueUrl"/>.</summary>
    Forwarded = 2,

    /// <summary>GitHub refused it too many times; it stays here only.</summary>
    Failed = 3,
}
