using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace RommClient.Web.Tests;

/// <summary>
/// Tests that a request's trace does not keep the sender's network address. Traces go to Seq, and the privacy page says the address
/// is not stored. (OpenTelemetry's ASP.NET Core instrumentation does not record it today; this keeps it that way.)
/// </summary>
public sealed class TracePrivacyTests : IDisposable
{
    private const string Sender = "203.0.113.9";   // a documentation address (RFC 5737), so no other test's request has it

    private readonly WebFactory _web = new(Samples.Releases);
    private readonly ConcurrentBag<Activity> _requests = new();
    private readonly ActivityListener _listener;

    public TracePrivacyTests()
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _requests.Add,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose() { _listener.Dispose(); _web.Dispose(); }

    private static bool IsThisRequest(Activity a) =>
        a.GetTagItem("url.path") as string == "/privacy" && a.GetTagItem("http.request.method") as string == "GET";

    [Fact]
    public async Task A_request_trace_does_not_carry_the_senders_address()
    {
        await _web.Server.SendAsync(context =>
        {
            context.Request.Method = "GET";
            context.Request.Path = "/privacy";
            context.Connection.RemoteIpAddress = IPAddress.Parse(Sender);
        });

        // The request's activity stops just after the test server hands back the response.
        for (int i = 0; i < 100 && !_requests.Any(IsThisRequest); i++) await Task.Delay(50);

        Activity request = Assert.Single(_requests, IsThisRequest);
        Assert.DoesNotContain(request.TagObjects, tag => Equals(tag.Value, Sender));
    }
}
