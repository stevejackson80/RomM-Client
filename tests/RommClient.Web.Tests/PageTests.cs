using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace RommClient.Web.Tests;

/// <summary>Tests that each page renders and shows what it should.</summary>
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
        Assert.Contains("https://github.com/stevejackson80/RomM-Client/releases/download/v0.8.3/RommClient-Setup-0.8.3.exe", html);
        Assert.Contains("https://github.com/stevejackson80/RomM-Client/releases/download/v0.8.3/RomM-Client-0.8.3-x86_64.AppImage", html);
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
        // The filter buttons, and one row for each of the 58 systems, each marked with what it needs.
        foreach (string? chip in new[] { "all", "none", "optional", "required", "format" })
            Assert.Contains($"data-chip=\"{chip}\"", html);
        Assert.Equal(58, System.Text.RegularExpressions.Regex.Matches(html, "data-row ").Count);
        int counts = new[] { "none", "optional", "required" }.Sum(n => System.Text.RegularExpressions.Regex.Matches(html, $"data-need=\"{n}\"").Count);
        Assert.Equal(58, counts);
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
