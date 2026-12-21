using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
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

        await DatabaseStartup.MigrateWhenReadyAsync(
            _ => ++tries < 4 ? throw ConnectionRefused() : Task.CompletedTask,
            (delay, _) => { waits.Add(delay); return Task.CompletedTask; },
            NullLogger.Instance, default);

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
            (_, _) => Task.CompletedTask, NullLogger.Instance, default));

        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task Startup_gives_up_once_the_database_has_been_away_too_long()
    {
        TimeSpan waited = TimeSpan.Zero;

        await Assert.ThrowsAsync<NpgsqlException>(() => DatabaseStartup.MigrateWhenReadyAsync(
            _ => throw ConnectionRefused(),
            (delay, _) => { waited += delay; return Task.CompletedTask; },
            NullLogger.Instance, default));

        Assert.InRange(waited, DatabaseStartup.GiveUpAfter, DatabaseStartup.GiveUpAfter + TimeSpan.FromSeconds(30));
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
        }
    }
}
