using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using RommClient.Api.Data;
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

/// <summary>The API in memory: a SQLite database instead of PostgreSQL, a clock the test moves, and the fake GitHub.</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public FakeGitHub GitHub { get; } = new();

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero));

    /// <summary>How many reports one sender may send in a window (kept high unless a test is about the limit).</summary>
    public int RateLimit { get; init; } = 1000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Reports:RateLimitPerWindow"] = RateLimit.ToString(),
            ["Reports:RetentionDays"] = "90",
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ReportsDb>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ReportsDb>>();
            services.AddDbContext<ReportsDb>(o => o.UseSqlite(_connection));

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            services.RemoveAll<IGitHubIssues>();
            services.AddSingleton<IGitHubIssues>(GitHub);

            // The background jobs are run by hand in the tests that are about them.
            services.RemoveAll<IHostedService>();
        });
    }

    public async Task<T> WithDb<T>(Func<ReportsDb, Task<T>> action)
    {
        using (IServiceScope scope = Services.CreateScope())
        {
            return await action(scope.ServiceProvider.GetRequiredService<ReportsDb>());
        }
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
