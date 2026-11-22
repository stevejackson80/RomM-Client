using System.Net;
using System.Net.Http.Json;
using RommClient.Contracts;

namespace RommClient.Web.Services;

/// <summary>What happened when the website sent a report to the API.</summary>
public sealed record SendResult(bool Ok, string? Reference, string? Problem)
{
    public static SendResult Sent(string reference) => new(true, reference, null);

    public static SendResult Failed(string problem) => new(false, null, problem);
}

public interface IReportsClient
{
    Task<SendResult> SendFeedbackAsync(FeedbackReport report, CancellationToken ct = default);
}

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

/// <summary>Limits how often one visitor can send a message from the website (the API limits the website as a whole as well).</summary>
public sealed class SubmitThrottle(TimeProvider clock)
{
    private readonly Dictionary<string, List<DateTimeOffset>> _sent = new();
    private readonly object _lock = new();

    public const int Allowed = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>True (and counted) if this visitor may send now.</summary>
    public bool Allow(string visitor)
    {
        lock (_lock)
        {
            DateTimeOffset now = clock.GetUtcNow();
            if (_sent.Count > 5_000) _sent.Clear();   // never grows without bound
            if (!_sent.TryGetValue(visitor, out List<DateTimeOffset>? times)) _sent[visitor] = times = [];
            times.RemoveAll(t => now - t > Window);
            if (times.Count >= Allowed) return false;
            times.Add(now);
            return true;
        }
    }
}
