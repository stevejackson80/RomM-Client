namespace RommClient.Api.GitHub;

/// <summary>Opens issues in the configured GitHub repository.</summary>
public interface IGitHubIssues
{
    bool Enabled { get; }

    /// <summary>Opens an issue and returns its number and web address. Throws <see cref="GitHubException"/> when GitHub refuses or can't be reached.</summary>
    Task<(int Number, string Url)> CreateAsync(string title, string body, CancellationToken ct);
}
