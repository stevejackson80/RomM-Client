using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace RommClient.Api.Data;

/// <summary>How the API connects to its PostgreSQL database.</summary>
public static class ReportsDatabase
{
    /// <summary>How many more times a failed command is tried after the first.</summary>
    internal const int Retries = 3;

    /// <summary>The longest wait between tries.</summary>
    internal static readonly TimeSpan LongestRetryWait = TimeSpan.FromSeconds(4);

    /// <summary>
    /// PostgreSQL, with a failed command tried again when the failure is one that passes (the server restarting drops every open
    /// connection with "terminating connection due to administrator command", 57P01, and refuses new ones until it is up). Npgsql decides
    /// which failures those are. The waits between tries are kept short, since whoever sent the report gives up after 15 to 20 seconds
    /// (the website and the app). That is not always enough: a report's checks, its GitHub wait (up to 8 seconds) and its save each
    /// retry, so with the database away the sender can give up while the API goes on and stores it. Neither the website nor the app
    /// sends it again by itself, so it is stored once. (A server that drops packets makes each try last the connection timeout, and
    /// then fewer tries fit.) EF Core logs each retry
    /// in Microsoft.EntityFrameworkCore.Infrastructure, which appsettings.json keeps at Information so restarts show in the logs.
    /// </summary>
    public static DbContextOptionsBuilder UseReportsDatabase(this DbContextOptionsBuilder options, string? connection) =>
        options.UseNpgsql(connection, npgsql => npgsql.EnableRetryOnFailure(Retries, LongestRetryWait, errorCodesToAdd: null));

    /// <summary>
    /// The health check's test: opens a connection once, outside the retrying strategy, so "/health" answers "unhealthy" straight
    /// away while the database is down instead of after every retry.
    /// </summary>
    public static async Task<bool> AnswersAsync(ReportsDb db, CancellationToken ct)
    {
        DbConnection connection = db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await connection.CloseAsync();
        return true;
    }

    /// <summary>
    /// Brings the database up to date, first checking on a plain connection that the server answers. While it does not, EF Core is
    /// not asked, so it writes no error of its own for each try: the startup wait's one-line warning says it. An answer that is
    /// itself a refusal that waiting will not mend (no database yet, a wrong password) goes on to the migration, which creates the
    /// database or reports the problem.
    /// </summary>
    public static async Task MigrateWhenAnsweringAsync(ReportsDb db, CancellationToken ct)
    {
        try
        {
            await AnswersAsync(db, ct);
        }
        catch (PostgresException ex) when (!ex.IsTransient)
        {
            // The server answered.
        }
        await db.Database.MigrateAsync(ct);
    }
}
