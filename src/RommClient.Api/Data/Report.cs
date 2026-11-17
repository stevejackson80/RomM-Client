using RommClient.Contracts;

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

/// <summary>One report as stored: whatever the player chose to send, plus where it has got to.</summary>
public sealed class Report
{
    public Guid Id { get; set; }

    /// <summary>The short reference the player quotes (see <see cref="ReportReference"/>); empty for a report stored before references existed.</summary>
    public string? Reference { get; set; }

    /// <summary>Issues: the part of the app the player chose.</summary>
    public string? Area { get; set; }

    public ReportKind Kind { get; set; }

    public DateTime CreatedAt { get; set; }

    public string AppVersion { get; set; } = "";

    public string Os { get; set; } = "";

    public string Architecture { get; set; } = "";

    /// <summary>Errors and issues: the title. Feedback has none.</summary>
    public string? Title { get; set; }

    /// <summary>The error message, the feedback, or the issue's description.</summary>
    public string Message { get; set; } = "";

    public string? Steps { get; set; }

    public string? Details { get; set; }

    public string? Platform { get; set; }

    public string? Emulator { get; set; }

    public string? Note { get; set; }

    public int? Rating { get; set; }

    /// <summary>An email address, if the player gave one. Never leaves this database (it is not put in the GitHub issue).</summary>
    public string? Contact { get; set; }

    public ForwardStatus Forward { get; set; }

    public int ForwardAttempts { get; set; }

    public DateTime? NextForwardAt { get; set; }

    public int? IssueNumber { get; set; }

    public string? IssueUrl { get; set; }

    public string? ForwardError { get; set; }
}
