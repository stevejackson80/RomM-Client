using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using RommClient.Contracts;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>Answers every request with the same text (the release list), and counts them.</summary>
internal sealed class FixedHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
{
    public int Requests;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Requests);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}

internal sealed class FakeReports : IReportsClient
{
    public List<FeedbackReport> Sent { get; } = [];

    public SendResult Result { get; set; } = SendResult.Sent(Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"));

    public Task<SendResult> SendFeedbackAsync(FeedbackReport report, CancellationToken ct = default)
    {
        Sent.Add(report);
        return Task.FromResult(Result);
    }
}

internal sealed class WebFactory(string releaseList) : WebApplicationFactory<Program>
{
    public FakeReports Reports { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IReportsClient>();
            services.AddSingleton<IReportsClient>(Reports);
            services.AddHttpClient<ReleaseFeed>().ConfigurePrimaryHttpMessageHandler(() => new FixedHandler(releaseList));
        });
    }
}

public static class Samples
{
    public const string Releases = """
        [
          {"tag_name":"v0.9.0","name":"RomM Client v0.9.0","draft":true,"prerelease":true,"published_at":"2026-12-01T10:00:00Z","assets":[{"name":"RommClient-Setup-0.9.0.exe","size":1,"browser_download_url":"https://example.test/draft.exe"}]},
          {"tag_name":"v0.8.3","name":"RomM Client v0.8.3","draft":false,"prerelease":true,"published_at":"2026-11-14T20:00:00Z","assets":[
            {"name":"RommClient-Setup-0.8.3.exe","size":16714182,"browser_download_url":"https://example.test/RommClient-Setup-0.8.3.exe"},
            {"name":"RomM-Client-0.8.3-x86_64.AppImage","size":20765176,"browser_download_url":"https://example.test/RomM-Client-0.8.3-x86_64.AppImage"},
            {"name":"SHA256SUMS.txt","size":193,"browser_download_url":"https://example.test/SHA256SUMS.txt"}]},
          {"tag_name":"v0.8.2","name":"RomM Client v0.8.2","draft":false,"prerelease":true,"published_at":"2026-11-14T18:00:00Z","assets":[]}
        ]
        """;
}

public sealed class PageTests : IDisposable
{
    private readonly WebFactory _web = new(Samples.Releases);
    private readonly HttpClient _http;

    public PageTests() => _http = _web.CreateClient();

    public void Dispose() { _http.Dispose(); _web.Dispose(); }

    private async Task<string> Page(string path)
    {
        var response = await _http.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task The_home_page_introduces_the_app_and_offers_the_newest_download()
    {
        var html = await Page("/");
        Assert.Contains("Your RomM library, on the big screen.", html);
        Assert.Contains("Download 0.8.3", html);                 // from the release list, not a fixed number
        Assert.Contains("pre-release", html);
        Assert.Contains("not made by or", html.ReplaceLineEndings(" ").Replace("  ", " "));   // the "unofficial" statement
    }

    [Fact]
    public async Task The_download_page_links_the_files_of_the_newest_published_release()
    {
        var html = await Page("/download");
        Assert.Contains("0.8.3", html);
        Assert.Contains("https://example.test/RommClient-Setup-0.8.3.exe", html);
        Assert.Contains("https://example.test/RomM-Client-0.8.3-x86_64.AppImage", html);
        Assert.DoesNotContain("draft.exe", html);                // a draft is never offered
        Assert.DoesNotContain("0.9.0", html);
        Assert.Contains("15.9 MB", html);
    }

    [Fact]
    public async Task The_privacy_page_says_reports_are_only_sent_on_request()
    {
        var html = await Page("/privacy");
        Assert.Contains("only when you ask it to", html);
        Assert.Contains("takes your server address, user names, passwords", html);
        Assert.Contains("nothing is sent until you choose Send", html);
    }

    [Fact]
    public async Task An_unknown_page_is_a_friendly_404()
    {
        var response = await _http.GetAsync("/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("That page isn", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_health_check_answers()
    {
        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/health")).StatusCode);
    }
}

public sealed class DownloadWithoutAListTests
{
    [Fact]
    public async Task When_the_release_list_cannot_be_read_the_page_still_works_and_links_to_GitHub()
    {
        using var web = new WebFactory("<html>nope</html>");
        using var http = web.CreateClient();
        var html = await http.GetStringAsync("/download");
        Assert.Contains("The newest version is on the releases page.", html);
        Assert.Contains("https://github.com/stevejackson80/RomM-Client-Releases/releases", html);
    }
}

public sealed partial class FeedbackFormTests : IDisposable
{
    private readonly WebFactory _web = new(Samples.Releases);
    private readonly HttpClient _http;

    public FeedbackFormTests() => _http = _web.CreateClient();

    public void Dispose() { _http.Dispose(); _web.Dispose(); }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    /// <summary>Fills in and sends the form the way a browser does (with the page's anti-forgery token and cookie).</summary>
    private async Task<(HttpResponseMessage Response, string Html)> Submit(string message, string? rating = "4", string? contact = null, string? website = null)
    {
        var form = await _http.GetStringAsync("/feedback");
        var token = TokenPattern().Match(form).Groups[1].Value;
        Assert.NotEmpty(token);

        var response = await _http.PostAsync("/feedback", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["_handler"] = "feedback",
            ["Model.Rating"] = rating ?? "",
            ["Model.Message"] = message,
            ["Model.Contact"] = contact ?? "",
            ["Model.Website"] = website ?? "",
        }));
        return (response, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_message_is_sent_to_the_API_and_the_visitor_is_given_the_reference()
    {
        var (response, html) = await Submit("It is great.", "5", "me@example.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Thank you", html);
        Assert.Contains("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", html);
        var sent = Assert.Single(_web.Reports.Sent);
        Assert.Equal(("It is great.", 5, "me@example.com", "website"), (sent.Message, sent.Rating, sent.Contact, sent.Client.AppVersion));
    }

    [Fact]
    public async Task An_empty_message_is_not_sent()
    {
        var (_, html) = await Submit("  ");
        Assert.Contains("Write a message first.", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_bad_email_address_is_not_sent()
    {
        var (_, html) = await Submit("Hello", contact: "not an address");
        Assert.Contains("doesn", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_program_that_fills_the_hidden_box_is_told_it_worked_and_nothing_is_sent()
    {
        var (_, html) = await Submit("Buy cheap things", website: "http://spam.example");
        Assert.Contains("Thank you", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task When_the_API_refuses_the_visitor_is_told_why_and_can_try_again()
    {
        _web.Reports.Result = SendResult.Failed("Too many messages were sent just now. Please try again in a few minutes.");
        var (_, html) = await Submit("Hello");
        Assert.Contains("Too many messages were sent just now", html);
        Assert.DoesNotContain("Thank you", html);
    }

    [Fact]
    public async Task One_visitor_can_only_send_a_few_messages_in_a_while()
    {
        for (var i = 0; i < SubmitThrottle.Allowed; i++) Assert.Contains("Thank you", (await Submit("Message " + i)).Html);
        var (_, html) = await Submit("One too many");
        Assert.Contains("Please wait a few minutes", html);
        Assert.Equal(SubmitThrottle.Allowed, _web.Reports.Sent.Count);
    }
}

public sealed class ServiceTests
{
    [Fact]
    public void The_throttle_lets_a_few_through_then_waits_for_the_window_to_pass()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
        var throttle = new SubmitThrottle(clock);

        for (var i = 0; i < SubmitThrottle.Allowed; i++) Assert.True(throttle.Allow("a"));
        Assert.False(throttle.Allow("a"));
        Assert.True(throttle.Allow("b"));                       // someone else is not held up

        clock.Advance(SubmitThrottle.Window + TimeSpan.FromSeconds(1));
        Assert.True(throttle.Allow("a"));
    }

    [Fact]
    public void The_newest_published_release_with_a_package_is_chosen()
    {
        var latest = ReleaseFeed.Parse(Samples.Releases)!;
        Assert.Equal("0.8.3", latest.Version);                  // the draft above it is skipped, the one below has no files
        Assert.True(latest.Prerelease);
        Assert.Equal("RommClient-Setup-0.8.3.exe", latest.Windows!.Name);
        Assert.Equal("RomM-Client-0.8.3-x86_64.AppImage", latest.Linux!.Name);
        Assert.Equal("https://github.com/stevejackson80/RomM-Client-Releases/releases/tag/v0.8.3", latest.Url);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""[{"tag_name":"v1","draft":false,"assets":[{"name":"notes.txt","browser_download_url":"https://x/notes.txt"}]}]""")]
    public void A_list_with_nothing_to_download_gives_no_release(string json) => Assert.Null(ReleaseFeed.Parse(json));
}
