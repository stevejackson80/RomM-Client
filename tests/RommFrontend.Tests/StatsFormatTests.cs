using RommFrontend.Core.Stats;

namespace RommFrontend.Tests;

/// <summary>Tests for stats format.</summary>
public sealed class StatsFormatTests
{
    [Theory]
    [InlineData(0, "Not played")]
    [InlineData(20_000, "<1m")]
    [InlineData(45 * 60_000, "45m")]
    [InlineData(65 * 60_000, "1h 05m")]
    [InlineData(12 * 3_600_000L + 40 * 60_000, "12h")]
    public void Durations_read_naturally(long ms, string expected) => Assert.Equal(expected, StatsFormat.Duration(ms));

    [Fact]
    public void Last_played_reads_as_relative_time()
    {
        DateTimeOffset now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("Never", StatsFormat.Ago(null, now));
        Assert.Equal("Today", StatsFormat.Ago(now.AddMinutes(-30), now));
        Assert.Equal("Yesterday", StatsFormat.Ago(now.AddDays(-1), now));
        Assert.Equal("5 days ago", StatsFormat.Ago(now.AddDays(-5), now));
        Assert.Equal("3 weeks ago", StatsFormat.Ago(now.AddDays(-21), now));
    }

    [Theory]
    [InlineData("completed_100", "Completed 100%")]
    [InlineData("never_playing", "Never playing")]
    [InlineData(null, "Not set")]
    [InlineData("something_new", "Not set")]
    public void Statuses_have_friendly_names(string? status, string expected) => Assert.Equal(expected, RomStatus.Display(status));

    [Fact]
    public void Playtime_index_adds_up_sessions_per_game_and_ignores_unattributed_ones()
    {
        DateTime t = DateTime.UtcNow;
        Dictionary<int, PlayTimeStat> index = PlaytimeIndex.Build(
        [
            new PlaySessionRecord { RomId = 1, DurationMs = 1000, EndTime = t },
            new PlaySessionRecord { RomId = 1, DurationMs = 2000, EndTime = t.AddHours(1) },
            new PlaySessionRecord { RomId = null, DurationMs = 9999 },
            new PlaySessionRecord { RomId = 2, DurationMs = 0 },
        ]);
        Assert.Equal(3000, index[1].TotalMs);
        Assert.Equal(2, index[1].Sessions);
        Assert.Equal(t.AddHours(1), index[1].LastEnd);
        Assert.False(index.ContainsKey(2));
        Assert.Single(index);
    }
}
