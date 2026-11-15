using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace RommClient.Api.Data;

/// <summary>Lets "dotnet ef" create the model for migrations without starting the app (and so without a database to connect to).</summary>
public sealed class ReportsDbFactory : IDesignTimeDbContextFactory<ReportsDb>
{
    public ReportsDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ReportsDb>().UseNpgsql("Host=localhost;Database=design-time-only").Options);
}
