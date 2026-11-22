namespace RommClient.Web.Tests;

/// <summary>Tests for download without a list.</summary>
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
