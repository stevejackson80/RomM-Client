namespace RommFrontend.Core.Emulators;

/// <summary>A download from a fixed address; the file name is the last part of the address.</summary>
public sealed record DirectUrl(string Url) : DownloadSource
{
    public override Task<(string, string)> ResolveAsync(HttpClient http, CancellationToken ct) =>
        Task.FromResult((Url, Path.GetFileName(new Uri(Url).AbsolutePath)));
}
