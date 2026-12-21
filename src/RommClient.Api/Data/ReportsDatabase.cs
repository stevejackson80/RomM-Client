using Microsoft.EntityFrameworkCore;

namespace RommClient.Api.Data;

/// <summary>How the API connects to its PostgreSQL database.</summary>
public static class ReportsDatabase
{
    /// <summary>
    /// PostgreSQL, with a failed command tried again when the failure is one that passes (the server restarting drops every open
    /// connection with "terminating connection due to administrator command", 57P01, and refuses new ones until it is up). Npgsql decides
    /// which failures those are; the defaults are 6 more tries after the first, waiting longer each time, up to 30 seconds between them.
    /// </summary>
    public static DbContextOptionsBuilder UseReportsDatabase(this DbContextOptionsBuilder options, string? connection) =>
        options.UseNpgsql(connection, npgsql => npgsql.EnableRetryOnFailure());
}
