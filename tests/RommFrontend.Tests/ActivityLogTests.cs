using RommFrontend.Core.Reports;

namespace RommFrontend.Tests;

/// <summary>Tests for activity log.</summary>
public sealed class ActivityLogTests
{
    [Fact]
    public void Recent_events_are_kept_in_order_up_to_a_limit_and_cut_to_one_line()
    {
        ActivityLog log = new(capacity: 3);
        log.Add("one");
        log.Add("two\nsecond line is dropped");
        log.Add(new string('x', 500));
        log.Add("four");
        log.Add("  ");

        IReadOnlyList<string> lines = log.Recent();
        Assert.Equal(3, lines.Count);
        Assert.EndsWith("two", lines[0]);
        Assert.EndsWith("…", lines[1]);
        Assert.True(lines[1].Length < 330);
        Assert.EndsWith("four", lines[2]);
        Assert.Single(log.Recent(1));
    }
}
