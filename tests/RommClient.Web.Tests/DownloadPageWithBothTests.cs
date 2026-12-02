namespace RommClient.Web.Tests;

/// <summary>Tests for download page with both.</summary>
public sealed class DownloadPageWithBothTests : IDisposable
{
    private readonly WebFactory _web = new("""
        [
          {"tag_name":"v1.1.0-rc.1","name":"RomM Client v1.1.0-rc.1","draft":false,"prerelease":true,"published_at":"2026-12-01T10:00:00Z","assets":[{"name":"RommClient-Setup-1.1.0-rc.1.exe","size":1048576,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v1.1.0-rc.1/RommClient-Setup-1.1.0-rc.1.exe"}]},
          {"tag_name":"v1.0.0","name":"RomM Client v1.0.0","draft":false,"prerelease":false,"published_at":"2026-11-20T10:00:00Z","assets":[{"name":"RommClient-Setup-1.0.0.exe","size":1048576,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v1.0.0/RommClient-Setup-1.0.0.exe"}]}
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
        Assert.Contains("https://github.com/stevejackson80/RomM-Client/releases/download/v1.0.0/RommClient-Setup-1.0.0.exe", html);
        Assert.Contains("Newer pre-release", html);
        Assert.Contains("https://github.com/stevejackson80/RomM-Client/releases/download/v1.1.0-rc.1/RommClient-Setup-1.1.0-rc.1.exe", html);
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
