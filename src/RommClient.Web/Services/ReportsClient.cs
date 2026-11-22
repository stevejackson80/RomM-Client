using System.Net;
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
                if (response.StatusCode == HttpStatusCode.TooManyRequests) return SendResult.Failed("Too many messages were sent just now. Please try again in a few minutes.");
                if (response.StatusCode == HttpStatusCode.BadRequest) return SendResult.Failed("The message could not be accepted. Check it and try again.");
                return SendResult.Failed("Something went wrong on our side. Please try again later.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return SendResult.Failed("The feedback service can't be reached right now. Please try again later.");
        }
    }
}
