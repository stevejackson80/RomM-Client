namespace RommClient.Web.Services;

/// <summary>One release of the app and the files to download it.</summary>
public sealed record LatestRelease(string Version, string Title, DateTimeOffset Published, bool Prerelease, string Url, ReleaseFile? Windows, ReleaseFile? Linux);
