using RommClient.Api.GitHub;

namespace RommClient.Api.Tests;

/// <summary>GitHub as the tests need it: on or off, answering or failing, and remembering what it was asked.</summary>
public sealed class FakeGitHub : IGitHubIssues
{
    public bool Enabled { get; set; } = true;

    /// <summary>When set, the next calls throw this instead of opening an issue.</summary>
    public GitHubException? Failure { get; set; }

    public List<(string Title, string Body)> Created { get; } = [];

    public Task<(int Number, string Url)> CreateAsync(string title, string body, CancellationToken ct)
    {
        if (Failure is { } failure) throw failure;
        Created.Add((title, body));
        int number = 100 + Created.Count;
        return Task.FromResult((number, $"https://github.com/example/repo/issues/{number}"));
    }
}
