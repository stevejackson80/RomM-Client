using Microsoft.Extensions.Time.Testing;
using RommClient.Web.Services;

namespace RommClient.Web.Tests;

/// <summary>Tests for service.</summary>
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
        Assert.Equal("https://github.com/stevejackson80/RomM-Client/releases/tag/v0.8.3", preview.Url);
        Assert.Same(preview, offer.Primary);
    }

    [Theory]
    [InlineData("https://example.test/RommClient-Setup-2.0.0.exe")]
    [InlineData("https://github.com/someone-else/RomM-Client/releases/download/v2.0.0/RommClient-Setup-2.0.0.exe")]
    [InlineData("https://github.com/stevejackson80/RomM-Client/releases/download/v1.0.0/RommClient-Setup-2.0.0.exe")]   // another release's file
    [InlineData("https://github.com/stevejackson80/RomM-Client/releases/download/v2.0.0/../../../../someone-else/x/a.exe")]
    [InlineData("https://github.com/stevejackson80/RomM-Client/releases/download/v2.0.0/other.exe")]   // not the file it is named as
    public void A_file_that_is_not_among_that_releases_downloads_is_not_linked(string address)
    {
        string newer = Release("v2.0.0", pre: false).Replace("https://github.com/stevejackson80/RomM-Client/releases/download/v2.0.0/RommClient-Setup-2.0.0.exe", address);

        Assert.Equal("1.0.0", ReleaseFeed.Parse(List(newer, Release("v1.0.0", pre: false)))!.Stable!.Version);
    }

    [Fact]
    public void A_tag_that_is_more_than_a_plain_version_name_is_not_listed()
    {
        Assert.Null(ReleaseFeed.Parse(List(Release("v2.0.0+a/b", pre: false))));
    }

    private static string Release(string tag, bool pre, string published = "2026-11-14T10:00:00Z") =>
        $$"""{"tag_name":"{{tag}}","name":"RomM Client {{tag}}","draft":false,"prerelease":{{(pre ? "true" : "false")}},"published_at":"{{published}}","assets":[{"name":"RommClient-Setup-{{tag.TrimStart('v')}}.exe","size":1048576,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/{{tag}}/RommClient-Setup-{{tag.TrimStart('v')}}.exe"}]}""";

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
