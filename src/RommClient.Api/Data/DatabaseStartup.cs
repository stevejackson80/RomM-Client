using Npgsql;

namespace RommClient.Api.Data;

/// <summary>
/// Brings the database up to date when the API starts, waiting for PostgreSQL when it is not answering yet (the server is starting
/// or restarting). Without the wait the API stopped on its first try, and Docker only started it again after a growing delay.
/// </summary>
public static class DatabaseStartup
{
    /// <summary>How long the API waits for the database, by the clock, before it gives up and stops.</summary>
    internal static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs <paramref name="migrate"/> until it works. A failure that passes (as Npgsql judges it) is logged in one line and tried
    /// again after a wait that doubles up to 30 seconds; any other failure, or one still there <see cref="GiveUpAfter"/> after the
    /// first try began (counting the time the tries take, not only the waits), is thrown. A host name that cannot be found is waited
    /// for too: on a Docker network the database's container may not have started yet, and the warning carries Npgsql's message.
    /// </summary>
    public static async Task MigrateWhenReadyAsync(Func<CancellationToken, Task> migrate, Func<TimeSpan, CancellationToken, Task> wait, TimeProvider clock, ILogger logger, CancellationToken ct)
    {
        long started = clock.GetTimestamp();
        TimeSpan delay = FirstWait;
        bool failed = false;
        while (true)
        {
            try
            {
                await migrate(ct);
                if (failed) logger.LogInformation("The database answered after {Seconds} seconds.", (int)clock.GetElapsedTime(started).TotalSeconds);
                return;
            }
            catch (Exception ex) when (IsTransient(ex) && clock.GetElapsedTime(started) < GiveUpAfter)
            {
                failed = true;
                logger.LogWarning("The database is not answering yet ({Message}). Trying again in {Seconds} seconds.", ex.Message, (int)delay.TotalSeconds);
                logger.LogDebug(ex, "The database's failure in full.");
            }
            await wait(delay, ct);
            delay = delay * 2 < LongestWait ? delay * 2 : LongestWait;
        }
    }

    /// <summary>
    /// <see cref="MigrateWhenReadyAsync"/>, and whether it worked. If it gives up it says why as a critical entry and runs
    /// <paramref name="stop"/> (which disposes the app's services, so the entry is flushed to Seq), and the caller ends the process with
    /// an exit code rather than an unhandled exception (which aborts it on Linux and prints the stack trace a second time).
    /// </summary>
    public static async Task<bool> MigrateOrStopAsync(Func<CancellationToken, Task> migrate, Func<TimeSpan, CancellationToken, Task> wait, TimeProvider clock, ILogger logger, Func<ValueTask> stop, CancellationToken ct)
    {
        try
        {
            await MigrateWhenReadyAsync(migrate, wait, clock, logger, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "The database could not be brought up to date, so the API is stopping.");
            await stop();
            return false;
        }
    }

    /// <summary>Whether Npgsql counts the failure as one that passes, either as it is or wrapped by EF Core.</summary>
    internal static bool IsTransient(Exception ex) =>
        ex is NpgsqlException { IsTransient: true } || ex.InnerException is NpgsqlException { IsTransient: true };
}
