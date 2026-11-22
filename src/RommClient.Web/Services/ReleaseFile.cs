namespace RommClient.Web.Services;

/// <summary>A file a release offers for download.</summary>
public sealed record ReleaseFile(string Name, string Url, long Size);
