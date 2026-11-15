namespace RommClient.Api.GitHub;

/// <summary>Where issue reports are also opened as GitHub issues. With no token nothing is sent to GitHub.</summary>
public sealed class GitHubOptions
{
    public const string Section = "GitHub";

    /// <summary>"owner/name" of the repository the issues are opened in.</summary>
    public string Repository { get; set; } = "";

    /// <summary>A fine-grained personal access token with "Issues: read and write" on that repository only. Kept on the server.</summary>
    public string Token { get; set; } = "";

    /// <summary>Labels put on every issue opened from a report.</summary>
    public string[] Labels { get; set; } = ["reported-from-client"];

    public bool Enabled => !string.IsNullOrWhiteSpace(Token) && Repository.Contains('/');
}
