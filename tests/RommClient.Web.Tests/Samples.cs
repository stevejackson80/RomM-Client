namespace RommClient.Web.Tests;

/// <summary>Release lists in the form GitHub returns them, for the tests.</summary>
public static class Samples
{
    public const string Releases = """
        [
          {"tag_name":"v0.9.0","name":"RomM Client v0.9.0","draft":true,"prerelease":true,"published_at":"2026-12-01T10:00:00Z","assets":[{"name":"RommClient-Setup-0.9.0.exe","size":1,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v0.9.0/draft.exe"}]},
          {"tag_name":"v0.8.3","name":"RomM Client v0.8.3","draft":false,"prerelease":true,"published_at":"2026-11-14T20:00:00Z","assets":[
            {"name":"RommClient-Setup-0.8.3.exe","size":16714182,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v0.8.3/RommClient-Setup-0.8.3.exe"},
            {"name":"RomM-Client-0.8.3-x86_64.AppImage","size":20765176,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v0.8.3/RomM-Client-0.8.3-x86_64.AppImage"},
            {"name":"SHA256SUMS.txt","size":193,"browser_download_url":"https://github.com/stevejackson80/RomM-Client/releases/download/v0.8.3/SHA256SUMS.txt"}]},
          {"tag_name":"v0.8.2","name":"RomM Client v0.8.2","draft":false,"prerelease":true,"published_at":"2026-11-14T18:00:00Z","assets":[]}
        ]
        """;
}
