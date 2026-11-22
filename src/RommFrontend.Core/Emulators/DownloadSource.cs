using System.Text.Json;

namespace RommFrontend.Core.Emulators;

/// <summary>Where an emulator package comes from. Resolved at install time so "latest" stays latest.</summary>
public abstract record DownloadSource
{
    /// <summary>Downloads and parses a JSON document (a release feed) without reflection.</summary>
    protected static async Task<JsonDocument> GetDocumentAsync(HttpClient http, string url, CancellationToken ct)
    {
        await using (Stream stream = await http.GetStreamAsync(url, ct))
        {
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        }
    }

    public abstract Task<(string Url, string FileName)> ResolveAsync(HttpClient http, CancellationToken ct);

    /// <summary>The latest build and when it was published (for the update check). By default the date is the file's own "Last-Modified".</summary>
    public virtual async Task<LatestBuild> ResolveBuildAsync(HttpClient http, CancellationToken ct)
    {
        (string? url, string? name) = await ResolveAsync(http, ct);
        return new LatestBuild(url, name, await LastModifiedAsync(http, url, ct), null);
    }

    /// <summary>When the server says a file was last changed, or null if it does not say.</summary>
    protected static async Task<DateTimeOffset?> LastModifiedAsync(HttpClient http, string url, CancellationToken ct)
    {
        using (HttpRequestMessage request = new(HttpMethod.Head, url))
        {
            using (HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                return response.IsSuccessStatusCode ? response.Content.Headers.LastModified : null;
            }
        }
    }
}
