namespace RommFrontend.Core.Emulators;

/// <summary>A build ready to download: where from, its file name, when it came out (null if unknown) and a name for it ("v2.1") if it has one.</summary>
public sealed record LatestBuild(string Url, string FileName, DateTimeOffset? Published, string? Label);
