using System.Net;
using Polly;
using RommClient.Contracts;

namespace RommClient.Web.Services;

/// <summary>Sends reports from the website's forms to the API.</summary>
public sealed class ReportsClient(HttpClient http) : IReportsClient
{
    public async Task<SendResult> SendFeedbackAsync(FeedbackReport report, CancellationToken ct = default)
    {
        try
        {
            using (HttpResponseMessage response = await http.PostAsJsonAsync("api/reports/feedback", report, ReportJson.Default.FeedbackReport, ct))
            {
                if (response.StatusCode == HttpStatusCode.Created)
                {
                    ReportReceipt? receipt = await response.Content.ReadFromJsonAsync(ReportJson.Default.ReportReceipt, ct);
                    return receipt is null ? SendResult.Failed("The server's answer could not be read.") : SendResult.Sent(receipt.ReferenceText);
                }
                if (response.StatusCode == HttpStatusCode.TooManyRequests) return SendResult.Failed("Too many messages were sent just now. Try again in a few minutes.");
                if (response.StatusCode == HttpStatusCode.BadRequest) return SendResult.Failed("The message could not be accepted. Check it and try again.");
                return SendResult.Failed("Something went wrong on our side. Try again later.");
            }
        }
        // ExecutionRejectedException: the shared resilience handler gave up (a try timed out, or its circuit breaker is open).
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ExecutionRejectedException)
        {
            return SendResult.Failed("The feedback service can't be reached right now. Try again later.");
        }
    }
}
