namespace RommClient.Api.GitHub;

/// <summary>A call to GitHub failed; <see cref="Retryable"/> says whether trying again later could work.</summary>
public sealed class GitHubException(string message, bool retryable) : Exception(message)
{
    /// <summary>False when trying again would get the same answer (a bad token, a missing repository).</summary>
    public bool Retryable { get; } = retryable;
}
