using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Polly.Timeout;
using RommClient.Contracts;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>
/// Tests that the website sends a report to the API once, even when the API fails: a second POST after a lost answer would store the
/// report twice and open a second GitHub issue.
/// </summary>
public sealed class ReportResendTests
{
    [Fact]
    public async Task A_report_the_API_fails_to_take_is_not_sent_again()
    {
        FixedHandler api = new("{}", HttpStatusCode.InternalServerError);
        using (WebApplicationFactory<Program> web = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddHttpClient<IReportsClient, ReportsClient>().ConfigurePrimaryHttpMessageHandler(() => api))))
        {
            IReportsClient reports = web.Services.GetRequiredService<IReportsClient>();

            SendResult result = await reports.SendFeedbackAsync(new FeedbackReport { Message = "Hello" });

            Assert.False(result.Ok);
            Assert.Equal(1, api.Requests);
        }
    }

    [Fact]
    public async Task A_report_the_resilience_handler_gives_up_on_is_a_plain_failure_not_an_exception()
    {
        using (WebApplicationFactory<Program> web = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddHttpClient<IReportsClient, ReportsClient>().ConfigurePrimaryHttpMessageHandler(() => new TimedOutHandler()))))
        {
            IReportsClient reports = web.Services.GetRequiredService<IReportsClient>();

            SendResult result = await reports.SendFeedbackAsync(new FeedbackReport { Message = "Hello" });

            Assert.False(result.Ok);
            Assert.Equal("The feedback service can't be reached right now. Try again later.", result.Problem);
        }
    }

    /// <summary>Fails every request the way the resilience handler does when a try runs past its time.</summary>
    private sealed class TimedOutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TimeoutRejectedException("The operation didn't complete within the allowed timeout.");
    }
}
