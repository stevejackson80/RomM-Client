namespace RommFrontend.Core.Library;

/// <summary>How to fetch a ROM from the server: which files, and whether the result is an archive.</summary>
/// <param name="ContentName">File-name segment of the content URL.</param>
/// <param name="FileIds">Restrict the download to these file ids (null = whatever the server packages by default).</param>
/// <param name="IsArchive">The server will send a zip that must be extracted.</param>
/// <param name="LocalName">File name to save a non-archive download as.</param>
public sealed record DownloadPlan(string ContentName, IReadOnlyList<int>? FileIds, bool IsArchive, string LocalName);
