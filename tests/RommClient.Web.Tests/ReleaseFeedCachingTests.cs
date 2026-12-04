using System.Net;
using Microsoft.Extensions.Caching.Memory;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>Tests for release feed caching.</summary>
public sealed class ReleaseFeedCachingTests
{
    [Fact]
    public void The_website_reads_the_list_on_the_release_list_branch()
    {
        Assert.Equal("https://raw.githubusercontent.com/stevejackson80/RomM-Client/release-list/releases.json", ReleaseFeed.ListUrl);
    }

    /// <summary>A web handler that answers from a function and can be told to fail, counting the requests it got.</summary>
    private sealed class Flaky(Func<string> answer) : HttpMessageHandler
    {
        public int Requests;
        public bool Fail;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Requests);
            if (Fail) throw new HttpRequestException("down");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer()) });
        }
    }

    private static string One(string tag) =>
        $$"""[{"tag_name":"{{tag}}","draft":false,"prerelease":true,"assets":[{"name":"RommClient-Setup-{{tag.TrimStart('v')}}.exe","browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/{{tag}}/RommClient-Setup-{{tag.TrimStart('v')}}.exe"}]}]""";

    [Fact]
    public async Task An_answer_is_reused_for_a_few_minutes_not_asked_for_on_every_page_view()
    {
        Flaky handler = new(() => One("v1.0.0-rc.1"));
        using (MemoryCache cache = new(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()))
        {
            ReleaseFeed feed = new(new HttpClient(handler), cache, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReleaseFeed>.Instance);

            Assert.Equal("1.0.0-rc.1", (await feed.GetAsync())!.Primary!.Version);
            await feed.GetAsync();
            await feed.GetAsync();
            Assert.Equal(1, handler.Requests);
            Assert.True(ReleaseFeed.Fresh <= TimeSpan.FromMinutes(5));   // so a new release shows up quickly
        }
    }

    [Fact]
    public async Task When_the_list_cannot_be_read_the_last_good_answer_is_kept()
    {
        Flaky handler = new(() => One("v1.0.0-rc.1"));
        using (MemoryCache cache = new(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()))
        {
            ReleaseFeed feed = new(new HttpClient(handler), cache, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReleaseFeed>.Instance);
            await feed.GetAsync();

            cache.Remove(ReleaseFeed.FreshKey);   // the answer has gone stale
            handler.Fail = true;
            Assert.Equal("1.0.0-rc.1", (await feed.GetAsync())!.Primary!.Version);   // still shown, not an empty page
            Assert.Equal(2, handler.Requests);
        }
    }

    [Fact]
    public async Task A_new_release_replaces_the_old_answer_once_it_is_stale()
    {
        string tag = "v1.0.0-rc.1";
        Flaky handler = new(() => One(tag));
        using (MemoryCache cache = new(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()))
        {
            ReleaseFeed feed = new(new HttpClient(handler), cache, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReleaseFeed>.Instance);
            await feed.GetAsync();

            tag = "v1.0.0-rc.2";
            cache.Remove(ReleaseFeed.FreshKey);
            Assert.Equal("1.0.0-rc.2", (await feed.GetAsync())!.Primary!.Version);
        }
    }
}
