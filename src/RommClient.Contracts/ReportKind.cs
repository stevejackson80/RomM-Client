namespace RommClient.Contracts;

/// <summary>What a report is: an error the player chose to send, feedback, or a problem they describe.</summary>
public enum ReportKind
{
    Error = 0,
    Feedback = 1,
    Issue = 2,
}
