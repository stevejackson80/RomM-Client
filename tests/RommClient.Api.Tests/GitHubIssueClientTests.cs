using Microsoft.Extensions.Options;
using Polly.Timeout;
using RommClient.Api.GitHub;

namespace RommClient.Api.Tests;

/// <summary>Tests for how the GitHub client reports a request the shared resilience handler gave up on.</summary>
public sealed class GitHubIssueClientTests
{
    [Fact]
    public async Task A_request_that_ran_past_its_time_is_a_GitHub_failure_to_try_again_later()
    {
        GitHubOptions settings = new() { Repository = "owner/repo", Token = "test-token" };
        using (HttpClient http = new(new TimedOutHandler()) { BaseAddress = new Uri("https://api.github.example/") })
        {
            GitHubIssueClient github = new(http, Options.Create(settings));

            GitHubException failure = await Assert.ThrowsAsync<GitHubException>(() => github.CreateAsync("t", "b", default));

            Assert.True(failure.Retryable);
        }
    }

    /// <summary>Fails every request the way the resilience handler does when a try runs past its time.</summary>
    private sealed class TimedOutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new TimeoutRejectedException("The operation didn't complete within the allowed timeout.");
    }
}
