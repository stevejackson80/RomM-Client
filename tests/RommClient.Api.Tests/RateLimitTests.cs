using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

/// <summary>Tests for rate limit.</summary>
public sealed class RateLimitTests
{
    [Fact]
    public async Task A_sender_over_the_limit_is_told_to_wait()
    {
        using (ApiFactory api = new() { RateLimit = 3 })
        {
            using (HttpClient http = api.CreateClient())
            {
                JsonContent report = JsonContent.Create(new FeedbackReport { Client = new ClientInfo { AppVersion = "1" }, Message = "m" }, options: new JsonSerializerOptions(JsonSerializerDefaults.Web));

                for (int i = 0; i < 3; i++)
                    Assert.Equal(HttpStatusCode.Created, (await http.PostAsync("/api/reports/feedback", Again(report))).StatusCode);

                HttpResponseMessage refused = await http.PostAsync("/api/reports/feedback", Again(report));
                Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
                Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero);
                Assert.Equal(3, await api.WithDb(db => db.Reports.CountAsync()));   // the refused one was not stored
            }
        }
    }

    private static HttpContent Again(JsonContent source) =>
        new StringContent(source.ReadAsStringAsync().Result, Encoding.UTF8, "application/json");
}
