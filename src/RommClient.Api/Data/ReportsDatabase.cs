using System.Data.Common;
using Microsoft.EntityFrameworkCore;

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
    /// which failures those are. The tries are kept short: whoever sent the report gives up after 15 to 20 seconds (the website and
    /// the app), so a try after that helps no one.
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
}
