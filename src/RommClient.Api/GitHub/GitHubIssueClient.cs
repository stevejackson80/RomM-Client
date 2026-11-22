using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RommClient.Api.GitHub;

/// <summary>Opens issues in the configured GitHub repository.</summary>
public interface IGitHubIssues
{
    bool Enabled { get; }

    /// <summary>Opens an issue and returns its number and web address. Throws <see cref="GitHubException"/> when GitHub refuses or can't be reached.</summary>
    Task<(int Number, string Url)> CreateAsync(string title, string body, CancellationToken ct);
}

public sealed class GitHubException(string message, bool retryable) : Exception(message)
{
    /// <summary>False when trying again would get the same answer (a bad token, a missing repository).</summary>
    public bool Retryable { get; } = retryable;
}

public sealed class GitHubIssueClient(HttpClient http, IOptions<GitHubOptions> options) : IGitHubIssues
{
    private GitHubOptions Options => options.Value;

    public bool Enabled => Options.Enabled;

    public async Task<(int Number, string Url)> CreateAsync(string title, string body, CancellationToken ct)
    {
        if (!Enabled) throw new GitHubException("GitHub is not set up on this server.", retryable: false);

        string json;
        using (MemoryStream ms = new())
        {
            using (Utf8JsonWriter w = new(ms))
            {
                w.WriteStartObject();
                w.WriteString("title", title);
                w.WriteString("body", body);
                w.WriteStartArray("labels");
                foreach (string label in Options.Labels) w.WriteStringValue(label);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            json = Encoding.UTF8.GetString(ms.ToArray());
        }

        using (HttpRequestMessage request = new(HttpMethod.Post, $"repos/{Options.Repository}/issues")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        })
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Options.Token);

            HttpResponseMessage response;
            try { response = await http.SendAsync(request, ct); }
            catch (HttpRequestException ex) { throw new GitHubException("Could not reach GitHub: " + ex.Message, retryable: true); }

            using (response)
            {
                string text = await response.Content.ReadAsStringAsync(ct);
                if (!response.IsSuccessStatusCode)
                {
                    bool retryable = (int)response.StatusCode is 408 or 429 or >= 500 || response.Headers.Contains("Retry-After");
                    throw new GitHubException($"GitHub answered {(int)response.StatusCode}: {Short(text)}", retryable);
                }
                using (JsonDocument doc = JsonDocument.Parse(text))
                {
                    int number = doc.RootElement.GetProperty("number").GetInt32();
                    string url = doc.RootElement.GetProperty("html_url").GetString() ?? "";
                    return (number, url);
                }
            }
        }
    }

    private static string Short(string text) => text.Length <= 200 ? text : text[..200] + "…";
}
