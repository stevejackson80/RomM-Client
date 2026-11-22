namespace RommClient.Web.Services;

/// <summary>
/// What to offer for download: the newest normal release (if there has been one), and the newest pre-release, but only when
/// it is newer than that normal release (there is nothing to gain from offering an older pre-release).
/// </summary>
public sealed record Downloads(LatestRelease? Stable, LatestRelease? Preview)
{
    /// <summary>The one the page leads with: the normal release if there is one, otherwise the pre-release.</summary>
    public LatestRelease? Primary => Stable ?? Preview;
}
