using RommClient.Contracts;

namespace RommClient.Web.Services;

/// <summary>How the website's feedback page sends a report on to the reports API.</summary>
public interface IReportsClient
{
    Task<SendResult> SendFeedbackAsync(FeedbackReport report, CancellationToken ct = default);
}
