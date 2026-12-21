using Npgsql;

namespace RommClient.Api.Data;

/// <summary>
/// Brings the database up to date when the API starts, waiting for PostgreSQL when it is not answering yet (the server is starting
/// or restarting). Without the wait the API stopped on its first try, and Docker only started it again after a growing delay.
/// </summary>
public static class DatabaseStartup
{
    /// <summary>How long the API waits for the database before it gives up and stops.</summary>
    internal static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs <paramref name="migrate"/> until it works. A failure that passes (as Npgsql judges it) is logged in one line and tried
    /// again after a wait that doubles up to 30 seconds; any other failure, or one still there after <see cref="GiveUpAfter"/>, is thrown.
    /// </summary>
    public static async Task MigrateWhenReadyAsync(Func<CancellationToken, Task> migrate, Func<TimeSpan, CancellationToken, Task> wait, ILogger logger, CancellationToken ct)
    {
        TimeSpan delay = FirstWait;
        TimeSpan waited = TimeSpan.Zero;
        while (true)
        {
            try
            {
                await migrate(ct);
                if (waited > TimeSpan.Zero) logger.LogInformation("The database answered after {Seconds} seconds.", (int)waited.TotalSeconds);
                return;
            }
            catch (Exception ex) when (IsTransient(ex) && waited < GiveUpAfter)
            {
                logger.LogWarning("The database is not answering yet ({Message}). Trying again in {Seconds} seconds.", ex.Message, (int)delay.TotalSeconds);
            }
            await wait(delay, ct);
            waited += delay;
            delay = delay * 2 < LongestWait ? delay * 2 : LongestWait;
        }
    }

    /// <summary>Whether Npgsql counts the failure as one that passes, either as it is or wrapped by EF Core.</summary>
    internal static bool IsTransient(Exception ex) =>
        ex is NpgsqlException { IsTransient: true } || ex.InnerException is NpgsqlException { IsTransient: true };
}
