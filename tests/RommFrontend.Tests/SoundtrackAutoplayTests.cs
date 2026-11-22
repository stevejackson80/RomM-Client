using RommFrontend.Core.Audio;

namespace RommFrontend.Tests;

/// <summary>Tests for soundtrack autoplay.</summary>
public sealed class SoundtrackAutoplayTests
{
    [Fact]
    public void Moving_to_another_game_stops_the_music() => Assert.True(SoundtrackAutoplay.ShouldStop(true, playingRomId: 1, selectedRomId: 2));

    [Fact]
    public void Moving_to_a_game_without_a_selection_stops_the_music() => Assert.True(SoundtrackAutoplay.ShouldStop(true, 1, null));

    [Fact]
    public void Staying_on_the_same_game_keeps_the_music_going() => Assert.False(SoundtrackAutoplay.ShouldStop(true, 1, 1));

    [Fact]
    public void Nothing_to_stop_when_nothing_is_playing() => Assert.False(SoundtrackAutoplay.ShouldStop(false, null, 2));

    [Theory]
    [InlineData(true, true, false, false, true)]    // the normal case: on, has a soundtrack
    [InlineData(false, true, false, false, false)]  // autoplay switched off in the menu
    [InlineData(true, false, false, false, false)]  // game has no soundtrack
    [InlineData(true, true, true, false, false)]    // you stopped it yourself: don't restart it
    [InlineData(true, true, false, true, false)]    // already playing
    public void Start_decision(bool enabled, bool has, bool stoppedByUser, bool playing, bool expected) =>
        Assert.Equal(expected, SoundtrackAutoplay.ShouldStart(enabled, has, stoppedByUser, playing));

    [Fact]
    public void Music_waits_for_the_selection_to_settle() => Assert.InRange(SoundtrackAutoplay.Settle.TotalMilliseconds, 300, 1500);
}
