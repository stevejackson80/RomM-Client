using Microsoft.EntityFrameworkCore;
using RommClient.Api.Data;
using RommClient.Api.Reports;
using RommClient.Contracts;

namespace RommClient.Api.Tests;

/// <summary>Tests for storing a report when a retried save finds the row already written.</summary>
public sealed class ReportSaveTests : IDisposable
{
    private readonly ApiFactory _api = new();
    public void Dispose() => _api.Dispose();

    private static Report Sample(Guid id, string reference) => new()
    {
        Id = id, Kind = ReportKind.Error, CreatedAt = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc), AppVersion = "1",
        Title = "t", Message = "m", Reference = reference,
    };

    [Fact]
    public async Task A_save_that_finds_its_own_report_already_written_counts_as_saved()
    {
        Guid id = Guid.NewGuid();
        // As if the first try's commit went through but its answer was lost on the way back.
        await _api.WithDb(async db => { db.Reports.Add(Sample(id, "AAAA-1111")); await db.SaveChangesAsync(); return 0; });

        await _api.WithDb(async db => { await ReportEndpoints.SaveAsync(db, Sample(id, "AAAA-1111"), default); return 0; });

        Assert.Equal(1, await _api.WithDb(db => db.Reports.CountAsync()));
    }

    [Fact]
    public async Task A_save_that_clashes_with_a_different_report_still_fails()
    {
        await _api.WithDb(async db => { db.Reports.Add(Sample(Guid.NewGuid(), "BBBB-2222")); await db.SaveChangesAsync(); return 0; });

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            _api.WithDb(async db => { await ReportEndpoints.SaveAsync(db, Sample(Guid.NewGuid(), "BBBB-2222"), default); return 0; }));
    }
}
