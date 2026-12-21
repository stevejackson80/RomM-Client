using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using RommClient.Api.Data;

namespace RommClient.Api.Tests;

/// <summary>Tests for how the API copes with PostgreSQL not answering: at startup, and when the server restarts under it.</summary>
public sealed class DatabaseStartupTests
{
    /// <summary>What PostgreSQL sends every open connection when it is shut down or restarted, as in the API's log.</summary>
    private static PostgresException AdminShutdown() =>
        new("terminating connection due to administrator command", "FATAL", "FATAL", PostgresErrorCodes.AdminShutdown);

    private static NpgsqlException ConnectionRefused() =>
        new("Failed to connect to 127.0.0.1:5432", new SocketException((int)SocketError.ConnectionRefused));

    [Fact]
    public async Task Startup_waits_for_a_database_that_is_not_answering_yet_and_then_migrates()
    {
        int tries = 0;
        List<TimeSpan> waits = new();
        FakeTimeProvider clock = new();

        await DatabaseStartup.MigrateWhenReadyAsync(
            _ => ++tries < 4 ? throw ConnectionRefused() : Task.CompletedTask,
            (delay, _) => { waits.Add(delay); clock.Advance(delay); return Task.CompletedTask; },
            clock, NullLogger.Instance, default);

        Assert.Equal(4, tries);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)], waits);
    }

    [Fact]
    public async Task Startup_stops_at_once_on_a_failure_that_waiting_will_not_mend()
    {
        int tries = 0;
        PostgresException wrongPassword = new("password authentication failed", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword);

        await Assert.ThrowsAsync<PostgresException>(() => DatabaseStartup.MigrateWhenReadyAsync(
            _ => { tries++; throw wrongPassword; },
            (_, _) => Task.CompletedTask, new FakeTimeProvider(), NullLogger.Instance, default));

        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task Startup_gives_up_once_the_database_has_been_away_too_long_counting_the_time_each_try_takes()
    {
        FakeTimeProvider clock = new();
        DateTimeOffset began = clock.GetUtcNow();

        // Each try takes Npgsql's 15 second connect timeout, as when the server drops packets instead of refusing.
        await Assert.ThrowsAsync<NpgsqlException>(() => DatabaseStartup.MigrateWhenReadyAsync(
            _ => { clock.Advance(TimeSpan.FromSeconds(15)); throw ConnectionRefused(); },
            (delay, _) => { clock.Advance(delay); return Task.CompletedTask; },
            clock, NullLogger.Instance, default));

        Assert.InRange(clock.GetUtcNow() - began, DatabaseStartup.GiveUpAfter, DatabaseStartup.GiveUpAfter + TimeSpan.FromSeconds(45));
    }

    [Fact]
    public async Task On_giving_up_the_reason_is_logged_before_the_app_is_stopped_and_the_caller_is_told()
    {
        RecordingLogger logger = new();
        List<string> order = new();
        PostgresException wrongPassword = new("password authentication failed", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword);

        bool migrated = await DatabaseStartup.MigrateOrStopAsync(
            _ => throw wrongPassword,
            (_, _) => Task.CompletedTask, new FakeTimeProvider(), logger,
            () => { order.Add($"stopped after {logger.Entries.Count(e => e.Level == LogLevel.Critical)} critical"); return ValueTask.CompletedTask; },
            default);

        Assert.False(migrated);
        Assert.Equal(["stopped after 1 critical"], order);
    }

    [Fact]
    public async Task Once_the_database_answers_the_app_is_not_stopped()
    {
        bool stopped = false;

        bool migrated = await DatabaseStartup.MigrateOrStopAsync(_ => Task.CompletedTask, (_, _) => Task.CompletedTask, new FakeTimeProvider(),
            new RecordingLogger(), () => { stopped = true; return ValueTask.CompletedTask; }, default);

        Assert.True(migrated);
        Assert.False(stopped);
    }

    [Fact]
    public async Task While_the_server_is_away_EF_Core_writes_no_error_of_its_own()
    {
        List<string> errors = new();
        DbContextOptionsBuilder<ReportsDb> options = new();
        options.UseReportsDatabase("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2")
            .LogTo(errors.Add, LogLevel.Error);
        using (ReportsDb db = new(options.Options))
        {
            NpgsqlException failure = await Assert.ThrowsAsync<NpgsqlException>(() => ReportsDatabase.MigrateWhenAnsweringAsync(db, default));
            Assert.True(DatabaseStartup.IsTransient(failure));   // so the startup wait logs its one line and tries again
        }
        Assert.Empty(errors);
    }

    [Fact]
    public void A_restarting_server_counts_as_a_failure_that_passes_whether_or_not_EF_Core_wrapped_it()
    {
        Assert.True(DatabaseStartup.IsTransient(ConnectionRefused()));
        Assert.True(DatabaseStartup.IsTransient(AdminShutdown()));
        Assert.True(DatabaseStartup.IsTransient(new InvalidOperationException("An exception has been raised that is likely due to a transient failure.", AdminShutdown())));
    }

    [Fact]
    public void The_reports_database_tries_a_dropped_command_again()
    {
        DbContextOptionsBuilder<ReportsDb> options = new();
        options.UseReportsDatabase("Host=localhost;Database=never-opened");
        using (ReportsDb db = new(options.Options))
        {
            IExecutionStrategy strategy = db.Database.CreateExecutionStrategy();
            Assert.True(strategy.RetriesOnFailure);
            ExecutionStrategy retrying = Assert.IsAssignableFrom<ExecutionStrategy>(strategy);
            Assert.Equal(ReportsDatabase.Retries, retrying.MaxRetryCount);
            Assert.Equal(ReportsDatabase.LongestRetryWait, retrying.MaxRetryDelay);
        }
    }

    [Fact]
    public void The_retry_settings_keep_the_waits_between_tries_under_the_websites_15_seconds()
    {
        // Guards the two settings only, not EF Core's timing. The website waits 15 seconds for the API (the app 20). With connections
        // refused, as while PostgreSQL restarts, a try takes next to nothing, so every retry has had its turn by then.
        Assert.True(ReportsDatabase.Retries * ReportsDatabase.LongestRetryWait < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task The_health_check_says_at_once_that_a_database_that_is_down_is_down()
    {
        DbContextOptionsBuilder<ReportsDb> options = new();
        options.UseReportsDatabase("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
        using (ReportsDb db = new(options.Options))
        {
            Stopwatch took = Stopwatch.StartNew();
            await Assert.ThrowsAsync<NpgsqlException>(() => ReportsDatabase.AnswersAsync(db, default));
            Assert.True(took.Elapsed < TimeSpan.FromSeconds(5), $"took {took.Elapsed}");   // one try; the retries' waits alone come to over 7 seconds
        }
    }
}
