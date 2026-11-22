namespace RommFrontend.Core.Updates;

/// <summary>A newer version found in the public releases repository, with the file to download for this computer.</summary>
public sealed record UpdateInfo(string Version, string Name, string Notes, DateTimeOffset Published, bool Prerelease,
    string AssetName, string AssetUrl, long Size, string? ChecksumsUrl);
