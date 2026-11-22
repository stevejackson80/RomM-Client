using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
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

    public SendResult Result { get; set; } = SendResult.Sent("ABCD-2345");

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
        HttpResponseMessage response = await _http.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task The_home_page_introduces_the_app_and_offers_the_newest_download()
    {
        string html = await Page("/");
        Assert.Contains("Your RomM library, on the big screen.", html);
        Assert.Contains("Download 0.8.3", html);                 // from the release list, not a fixed number
        Assert.Contains("Currently released as a pre-release", html);
        Assert.Contains("not made by or", html.ReplaceLineEndings(" ").Replace("  ", " "));   // the "unofficial" statement
    }

    [Fact]
    public async Task The_download_page_links_the_files_of_the_newest_published_release()
    {
        string html = await Page("/download");
        Assert.Contains("0.8.3", html);
        Assert.Contains("https://example.test/RommClient-Setup-0.8.3.exe", html);
        Assert.Contains("https://example.test/RomM-Client-0.8.3-x86_64.AppImage", html);
        Assert.DoesNotContain("draft.exe", html);                // a draft is never offered
        Assert.DoesNotContain("0.9.0", html);
        Assert.Contains("15.9 MB", html);
        Assert.Contains("There is no normal release yet", html);   // only a pre-release exists
        Assert.DoesNotContain("Latest release", html);
    }

    [Fact]
    public async Task The_privacy_page_says_reports_are_only_sent_on_request()
    {
        string html = await Page("/privacy");
        Assert.Contains("only when you ask it to", html);
        Assert.Contains("takes your server address, user names, passwords", html);
        Assert.Contains("nothing is sent until you choose Send", html);
    }

    public static TheoryData<string> AllPages => ["/", "/features", "/platforms", "/getting-started", "/download", "/feedback", "/privacy"];

    [Theory]
    [MemberData(nameof(AllPages))]
    public async Task Every_page_has_the_theme_switch_the_navigation_and_the_app_icon(string path)
    {
        string html = await Page(path);
        Assert.Contains("id=\"theme-toggle\"", html);
        foreach (string? link in new[] { "href=\"/features\"", "href=\"/platforms\"", "href=\"/getting-started\"", "href=\"/download\"" })
            Assert.Contains(link, html);
        Assert.Contains("img/icon-64", html);
        Assert.DoesNotContain("\"icon.png\"", html);   // the old file that was never there
    }

    [Theory]
    [InlineData("/features", "Features")]
    [InlineData("/platforms", "Platforms")]
    [InlineData("/getting-started", "Getting started")]
    [InlineData("/feedback", "Feedback")]
    [InlineData("/download", "Download")]
    public async Task The_page_being_shown_is_the_highlighted_link_in_the_navigation_and_no_other_is(string path, string label)
    {
        string html = await Page(path);
        string nav = Regex.Match(html, "<nav class=\"nav\".*?</nav>", RegexOptions.Singleline).Value;
        List<string> current = Regex.Matches(nav, "<a [^>]*aria-current=\"page\"[^>]*>([^<]*)</a>").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal([label], current);
        Assert.Single(Regex.Matches(nav, "class=\"current\""));
    }

    [Fact]
    public async Task Every_jump_link_on_the_features_page_leads_to_a_section_of_that_page()
    {
        // The pages have <base href="/">, so a bare "#browse" would go to the home page: the links must name the page.
        string html = await Page("/features");
        List<string> links = Regex.Matches(Regex.Match(html, "<ul class=\"toc\".*?</ul>", RegexOptions.Singleline).Value, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.True(links.Count >= 10);
        foreach (string? link in links)
        {
            Assert.StartsWith("/features#", link);
            Assert.Contains($"id=\"{link["/features#".Length..]}\"", html);
        }
        Assert.DoesNotContain("href=\"#", html);   // nowhere on the page
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/privacy")]
    [InlineData("/features?ref=x")]
    public async Task A_page_without_a_link_in_the_navigation_highlights_nothing_and_a_query_does_not_matter(string path)
    {
        string html = await Page(path);
        string nav = Regex.Match(html, "<nav class=\"nav\".*?</nav>", RegexOptions.Singleline).Value;
        Assert.Equal(path.StartsWith("/features") ? 1 : 0, Regex.Matches(nav, "aria-current=\"page\"").Count);
        Assert.DoesNotContain("class=\"cta\"", nav);   // the Download link is no longer always highlighted
    }

    [Theory]
    [MemberData(nameof(AllPages))]
    public async Task Every_picture_script_and_stylesheet_a_page_points_at_exists(string path)
    {
        string html = await Page(path);
        List<string> urls = Regex.Matches(html, "(?:src|href)=\"(/?[^\"#:]+\\.(?:png|ico|js|css))\"").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.NotEmpty(urls);
        foreach (string? url in urls)
        {
            HttpResponseMessage response = await _http.GetAsync(url.StartsWith('/') ? url : "/" + url);
            Assert.True(response.IsSuccessStatusCode, $"{path} points at {url}, which answered {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task The_favicon_is_served()
    {
        HttpResponseMessage response = await _http.GetAsync("/favicon.ico");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_features_page_shows_real_screenshots_with_descriptions()
    {
        string html = await Page("/features");
        Assert.True(Regex.Matches(html, "img/screens/[a-z-]+[^\"]*\\.png").Count >= 8, "expected the real screenshots on the features page");
        Assert.Contains("Game updates and DLC", html);
        Assert.Contains("Who's playing?", html);
        Assert.DoesNotContain("class=\"mock", html);
    }

    [Fact]
    public async Task The_features_page_covers_the_controller_setup_emulator_updates_and_the_report_wizard_with_their_pictures()
    {
        string html = await Page("/features");
        foreach (string? id in new[] { "controllers", "emulator-updates" }) Assert.Contains($"id=\"{id}\"", html);
        foreach (string? picture in new[] { "controller", "emulator-updates", "checking", "report" }) Assert.Matches($"img/screens/{picture}[^\"]*\\.png", html);   // (the file names carry a fingerprint)
        Assert.Contains("Checking emulators", html);
        Assert.Contains("Check for emulator updates", html);
        Assert.Contains("Controller test", html);
        Assert.Contains("ABCD-EFGH", html);                 // the short reference a report is given
        Assert.Contains("Nintendo button names", html);     // Xbox, PlayStation and Nintendo
    }

    [Theory]
    [InlineData("/download")]
    [InlineData("/getting-started")]
    [InlineData("/features")]
    public async Task The_pages_that_tell_you_how_to_install_say_plainly_that_Linux_has_had_far_less_testing_and_the_controller_setup_only_Windows(string path)
    {
        string html = await Page(path);
        Assert.Contains("far less testing than Windows", html);
        Assert.Contains("controller setup", html);
        Assert.Contains("only been tried on Windows", html);
    }

    [Fact]
    public async Task The_platforms_and_getting_started_pages_explain_the_emulators_and_the_first_steps()
    {
        string platforms = await Page("/platforms");
        Assert.Contains("DuckStation", platforms);
        Assert.Contains("RPCS3", platforms);
        string start = await Page("/getting-started");
        Assert.Contains("Connect to your server", start);
    }

    [Fact]
    public async Task The_platforms_page_says_what_to_add_to_romm_and_has_filters_that_count_every_system()
    {
        string html = await Page("/platforms");
        // What to add and the limits, by name.
        Assert.Contains("neogeo.zip", html);
        Assert.Contains("PS3UPDAT.PUP", html);
        Assert.Contains("cdimono1.zip", html);
        Assert.Contains("MAME 0.78 / 2003-Plus", html);
        Assert.Contains("kick34005.A500", html);
        // The filter buttons, and one row for each of the 54 systems, each marked with what it needs.
        foreach (string? chip in new[] { "all", "none", "optional", "required", "format" })
            Assert.Contains($"data-chip=\"{chip}\"", html);
        Assert.Equal(54, System.Text.RegularExpressions.Regex.Matches(html, "data-row ").Count);
        int counts = new[] { "none", "optional", "required" }.Sum(n => System.Text.RegularExpressions.Regex.Matches(html, $"data-need=\"{n}\"").Count);
        Assert.Equal(54, counts);
        Assert.Matches(@"platforms[.\w-]*\.js", await Page("/"));   // the script that makes the buttons and search work (its address carries a fingerprint)
    }

    [Fact]
    public void The_stylesheet_has_light_and_dark_colours_and_follows_the_device_by_default()
    {
        string css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RommClient.Web", "wwwroot", "app.css"));
        Assert.Contains("prefers-color-scheme: dark", css);
        Assert.Contains(":root[data-theme=\"dark\"]", css);
        Assert.Contains("data-theme=\"light\"", css);
    }

    [Fact]
    public async Task An_unknown_page_is_a_friendly_404()
    {
        HttpResponseMessage response = await _http.GetAsync("/nothing-here");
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
        using (WebFactory web = new("<html>nope</html>"))
        {
            using (HttpClient http = web.CreateClient())
            {
                string html = await http.GetStringAsync("/download");
                Assert.Contains("The newest version is on the releases page.", html);
                Assert.Contains("https://github.com/stevejackson80/RomM-Client-Releases/releases", html);
            }
        }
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
        string form = await _http.GetStringAsync("/feedback");
        string token = TokenPattern().Match(form).Groups[1].Value;
        Assert.NotEmpty(token);

        HttpResponseMessage response = await _http.PostAsync("/feedback", new FormUrlEncodedContent(new Dictionary<string, string>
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
        (HttpResponseMessage? response, string? html) = await Submit("It is great.", "5", "me@example.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Thank you", html);
        Assert.Contains("ABCD-2345", html);
        FeedbackReport sent = Assert.Single(_web.Reports.Sent);
        Assert.Equal(("It is great.", 5, "me@example.com", "website"), (sent.Message, sent.Rating, sent.Contact, sent.Client.AppVersion));
    }

    [Fact]
    public async Task An_empty_message_is_not_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("  ");
        Assert.Contains("Write a message first.", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_bad_email_address_is_not_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("Hello", contact: "not an address");
        Assert.Contains("doesn", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task A_program_that_fills_the_hidden_box_is_told_it_worked_and_nothing_is_sent()
    {
        (HttpResponseMessage _, string? html) = await Submit("Buy cheap things", website: "http://spam.example");
        Assert.Contains("Thank you", html);
        Assert.Empty(_web.Reports.Sent);
    }

    [Fact]
    public async Task When_the_API_refuses_the_visitor_is_told_why_and_can_try_again()
    {
        _web.Reports.Result = SendResult.Failed("Too many messages were sent just now. Please try again in a few minutes.");
        (HttpResponseMessage _, string? html) = await Submit("Hello");
        Assert.Contains("Too many messages were sent just now", html);
        Assert.DoesNotContain("Thank you", html);
    }

    [Fact]
    public async Task One_visitor_can_only_send_a_few_messages_in_a_while()
    {
        for (int i = 0; i < SubmitThrottle.Allowed; i++) Assert.Contains("Thank you", (await Submit("Message " + i)).Html);
        (HttpResponseMessage _, string? html) = await Submit("One too many");
        Assert.Contains("Please wait a few minutes", html);
        Assert.Equal(SubmitThrottle.Allowed, _web.Reports.Sent.Count);
    }
}

public sealed class ServiceTests
{
    [Fact]
    public void The_throttle_lets_a_few_through_then_waits_for_the_window_to_pass()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));
        SubmitThrottle throttle = new(clock);

        for (int i = 0; i < SubmitThrottle.Allowed; i++) Assert.True(throttle.Allow("a"));
        Assert.False(throttle.Allow("a"));
        Assert.True(throttle.Allow("b"));                       // someone else is not held up

        clock.Advance(SubmitThrottle.Window + TimeSpan.FromSeconds(1));
        Assert.True(throttle.Allow("a"));
    }

    [Fact]
    public void With_only_pre_releases_the_newest_by_version_is_offered_as_the_pre_release()
    {
        Downloads offer = ReleaseFeed.Parse(Samples.Releases)!;
        Assert.Null(offer.Stable);
        LatestRelease preview = offer.Preview!;
        Assert.Equal("0.8.3", preview.Version);                 // the draft above it is skipped, the one below has no files
        Assert.True(preview.Prerelease);
        Assert.Equal("RommClient-Setup-0.8.3.exe", preview.Windows!.Name);
        Assert.Equal("RomM-Client-0.8.3-x86_64.AppImage", preview.Linux!.Name);
        Assert.Equal("https://github.com/stevejackson80/RomM-Client-Releases/releases/tag/v0.8.3", preview.Url);
        Assert.Same(preview, offer.Primary);
    }

    private static string Release(string tag, bool pre, string published = "2026-11-14T10:00:00Z") =>
        $$"""{"tag_name":"{{tag}}","name":"RomM Client {{tag}}","draft":false,"prerelease":{{(pre ? "true" : "false")}},"published_at":"{{published}}","assets":[{"name":"RommClient-Setup-{{tag.TrimStart('v')}}.exe","size":1048576,"browser_download_url":"https://example.test/{{tag}}.exe"}]}""";

    private static string List(params string[] releases) => "[" + string.Join(",", releases) + "]";

    [Fact]
    public void A_newer_pre_release_is_offered_beside_the_latest_normal_release()
    {
        Downloads offer = ReleaseFeed.Parse(List(Release("v1.1.0-rc.1", pre: true), Release("v1.0.0", pre: false), Release("v0.9.0", pre: false)))!;
        Assert.Equal("1.0.0", offer.Stable!.Version);
        Assert.Equal("1.1.0-rc.1", offer.Preview!.Version);
        Assert.Same(offer.Stable, offer.Primary);                // the page leads with the normal release
    }

    [Fact]
    public void A_pre_release_that_is_not_newer_than_the_latest_normal_release_is_not_offered()
    {
        Downloads offer = ReleaseFeed.Parse(List(Release("v1.0.0", pre: false), Release("v1.0.0-rc.2", pre: true), Release("v0.9.0-beta.1", pre: true)))!;
        Assert.Equal("1.0.0", offer.Stable!.Version);
        Assert.Null(offer.Preview);
    }

    [Fact]
    public void The_order_of_the_list_does_not_matter_only_the_version_numbers()
    {
        // oldest first, the way a list that is not sorted might come
        Downloads offer = ReleaseFeed.Parse(List(Release("v0.9.0", pre: false), Release("v0.10.0", pre: false), Release("v1.0.0-rc.9", pre: true), Release("v1.0.0-rc.10", pre: true), Release("v1.0.0-rc.2", pre: true)))!;
        Assert.Equal("0.10.0", offer.Stable!.Version);           // 0.10.0 is newer than 0.9.0
        Assert.Equal("1.0.0-rc.10", offer.Preview!.Version);     // rc.10 is newer than rc.9
    }

    [Fact]
    public void A_release_without_files_and_a_draft_are_never_offered()
    {
        string noFiles = """{"tag_name":"v2.0.0","draft":false,"prerelease":false,"assets":[]}""";
        string draft = """{"tag_name":"v3.0.0","draft":true,"prerelease":false,"assets":[{"name":"RommClient-Setup-3.0.0.exe","browser_download_url":"https://x/y.exe"}]}""";
        Downloads offer = ReleaseFeed.Parse(List(noFiles, draft, Release("v1.0.0", pre: false)))!;
        Assert.Equal("1.0.0", offer.Stable!.Version);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""[{"tag_name":"v1","draft":false,"assets":[{"name":"notes.txt","browser_download_url":"https://x/notes.txt"}]}]""")]
    [InlineData("""[{"tag_name":"latest","draft":false,"assets":[{"name":"RommClient-Setup-1.exe","browser_download_url":"https://x/a.exe"}]}]""")]   // not a version
    public void A_list_with_nothing_to_download_gives_no_release(string json) => Assert.Null(ReleaseFeed.Parse(json));

    // ---- version order

    [Theory]
    [InlineData("1.0.0", "1.0.0-rc.2", true)]               // a release is newer than its pre-releases
    [InlineData("1.0.0-rc.2", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.10", "1.0.0-rc.9", true)]         // numbers, not text
    [InlineData("1.0.0-rc.1", "1.0.0-rc", true)]            // more parts are newer
    [InlineData("1.0.0-rc.1", "1.0.0-beta.9", true)]        // rc is after beta
    [InlineData("1.0.0-1", "1.0.0-rc", false)]              // numbers come before words
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("v2.0", "1.9.9", true)]                     // a leading v and a missing patch number
    [InlineData("1.0.0+abc", "1.0.0", false)]               // build information does not count
    public void Versions_are_ordered_the_way_semantic_versions_are(string a, string b, bool aIsNewer) =>
        Assert.Equal(aIsNewer, ReleaseVersion.Parse(a)! > ReleaseVersion.Parse(b)!);

    [Fact]
    public void Equal_versions_are_equal_and_rubbish_is_not_a_version()
    {
        Assert.Equal(0, ReleaseVersion.Parse("v1.2.3")!.CompareTo(ReleaseVersion.Parse("1.2.3+build")));
        Assert.Equal("1.0.0-rc.1", ReleaseVersion.Parse("v1.0.0-rc.1+sha")!.Text);
        foreach (string? bad in new[] { "", " ", "latest", "1", "a.b.c", "1.x.0", "-1.0.0" }) Assert.Null(ReleaseVersion.Parse(bad));
    }
}

public sealed class ReleaseFeedCachingTests
{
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
        $$"""[{"tag_name":"{{tag}}","draft":false,"prerelease":true,"assets":[{"name":"RommClient-Setup-{{tag.TrimStart('v')}}.exe","browser_download_url":"https://x/a.exe"}]}]""";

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

public sealed class DownloadPageWithBothTests : IDisposable
{
    private readonly WebFactory _web = new("""
        [
          {"tag_name":"v1.1.0-rc.1","name":"RomM Client v1.1.0-rc.1","draft":false,"prerelease":true,"published_at":"2026-12-01T10:00:00Z","assets":[{"name":"RommClient-Setup-1.1.0-rc.1.exe","size":1048576,"browser_download_url":"https://example.test/rc.exe"}]},
          {"tag_name":"v1.0.0","name":"RomM Client v1.0.0","draft":false,"prerelease":false,"published_at":"2026-11-20T10:00:00Z","assets":[{"name":"RommClient-Setup-1.0.0.exe","size":1048576,"browser_download_url":"https://example.test/stable.exe"}]}
        ]
        """);
    private readonly HttpClient _http;

    public DownloadPageWithBothTests() => _http = _web.CreateClient();

    public void Dispose() { _http.Dispose(); _web.Dispose(); }

    [Fact]
    public async Task The_download_page_offers_the_latest_release_and_the_newer_pre_release()
    {
        string html = await _http.GetStringAsync("/download");
        Assert.Contains("Latest release", html);
        Assert.Contains("https://example.test/stable.exe", html);
        Assert.Contains("Newer pre-release", html);
        Assert.Contains("https://example.test/rc.exe", html);
        Assert.True(html.IndexOf("Latest release", StringComparison.Ordinal) < html.IndexOf("Newer pre-release", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_home_page_leads_with_the_normal_release_and_mentions_the_pre_release()
    {
        string html = await _http.GetStringAsync("/");
        Assert.Contains("Download 1.0.0<", html);
        Assert.Contains("A newer pre-release, 1.1.0-rc.1", html);
        Assert.DoesNotContain("Currently released as a pre-release", html);
    }
}
