namespace RommClient.Contracts;

/// <summary>The answer to a report that was stored.</summary>
/// <param name="Id">The report's reference, to quote if the player writes in about it.</param>
/// <param name="IssueUrl">Where the issue is on GitHub, when one was opened (only for an <see cref="IssueReport"/>, and only once GitHub has taken it).</param>
/// <param name="Reference">The short reference (see <see cref="ReportReference"/>); an older service does not send one.</param>
public sealed record ReportReceipt(Guid Id, string? IssueUrl, string? Reference = null)
{
    /// <summary>The reference to show the player: the service's, or one worked out from the id.</summary>
    public string ReferenceText => Reference ?? ReportReference.FromId(Id);
}
