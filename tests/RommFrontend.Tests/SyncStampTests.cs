using RommFrontend.Core.Saves;

namespace RommFrontend.Tests;

/// <summary>Tests for sync stamp.</summary>
public sealed class SyncStampTests
{
    [Fact]
    public void The_same_server_copy_is_recognised_whether_the_time_has_microseconds_or_not()
    {
        // What the real server did: "...:37.7137990+00:00" in the upload response, "...:37+00:00" in the listing.
        DateTimeOffset response = DateTimeOffset.Parse("2026-11-11T15:06:37.7137990+00:00");
        DateTimeOffset listing = DateTimeOffset.Parse("2026-11-11T15:06:37+00:00");
        Assert.True(SyncStamp.Same(SyncStamp.FromTime(response, 20670502), SyncStamp.FromTime(listing, 20670502)));
    }

    [Fact]
    public void Stamps_saved_by_an_earlier_version_still_match_the_new_ones()
    {
        string oldFormat = "2026-11-11T15:06:37.7137990+00:00|20670502";
        Assert.True(SyncStamp.Same(oldFormat, SyncStamp.FromTime(DateTimeOffset.Parse("2026-11-11T15:06:37+00:00"), 20670502)));
    }

    [Fact]
    public void A_different_size_or_a_later_time_is_a_different_copy()
    {
        DateTimeOffset t = DateTimeOffset.Parse("2026-11-11T15:06:37+00:00");
        Assert.False(SyncStamp.Same(SyncStamp.FromTime(t, 100), SyncStamp.FromTime(t, 101)));
        Assert.False(SyncStamp.Same(SyncStamp.FromTime(t, 100), SyncStamp.FromTime(t.AddMinutes(5), 100)));
    }

    [Fact]
    public void Content_hashes_are_compared_exactly()
    {
        Assert.True(SyncStamp.Same("abc123", "abc123"));
        Assert.False(SyncStamp.Same("abc123", "abc124"));
        Assert.False(SyncStamp.Same(null, "abc123"));
    }
}
