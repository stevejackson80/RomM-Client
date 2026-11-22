using Microsoft.EntityFrameworkCore;
using RommClient.Contracts;

namespace RommClient.Api.Data;

/// <summary>The reports API's database: the reports people have sent.</summary>
public sealed class ReportsDb(DbContextOptions<ReportsDb> options) : DbContext(options)
{
    public DbSet<Report> Reports => Set<Report>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Report>(e =>
        {
            e.ToTable("reports");
            e.HasKey(r => r.Id);
            e.Property(r => r.Kind).HasConversion<int>();
            e.Property(r => r.Forward).HasConversion<int>();
            e.Property(r => r.AppVersion).HasMaxLength(ReportLimits.AppVersion);
            e.Property(r => r.Os).HasMaxLength(ReportLimits.Os);
            e.Property(r => r.Architecture).HasMaxLength(ReportLimits.Architecture);
            e.Property(r => r.Title).HasMaxLength(ReportLimits.Title);
            e.Property(r => r.Reference).HasMaxLength(9);
            e.Property(r => r.Area).HasMaxLength(ReportLimits.Name);
            e.Property(r => r.Platform).HasMaxLength(ReportLimits.Name);
            e.Property(r => r.Emulator).HasMaxLength(ReportLimits.Name);
            e.Property(r => r.Contact).HasMaxLength(ReportLimits.Contact);
            e.Property(r => r.IssueUrl).HasMaxLength(300);
            e.Property(r => r.ForwardError).HasMaxLength(500);
            e.HasIndex(r => r.Reference).IsUnique();
            e.HasIndex(r => new { r.Kind, r.CreatedAt });
            e.HasIndex(r => new { r.Forward, r.NextForwardAt });
        });
    }
}
