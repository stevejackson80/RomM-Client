using RommClient.Contracts;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>A reports client that keeps what it was asked to send instead of calling the API.</summary>
internal sealed class FakeReports : IReportsClient
{
    public List<FeedbackReport> Sent { get; } = [];

    public SendResult Result { get; set; } = SendResult.Sent("ABCD-2345");

    public Task<SendResult> SendFeedbackAsync(FeedbackReport report, CancellationToken ct = default)
    {
        Sent.Add(report);
        return Task.FromResult(Result);
    }
}
