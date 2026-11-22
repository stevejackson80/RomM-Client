using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for quit combo.</summary>
public sealed class QuitComboTests
{
    private static readonly DateTime T = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0x0030, true)]    // Back + Start
    [InlineData(0x0010, false)]   // Start alone
    [InlineData(0x0020, false)]   // Back alone
    [InlineData(0x1030, true)]    // plus A held
    public void Xbox_combo_is_Back_and_Start_together(int buttons, bool expected) => Assert.Equal(expected, QuitCombo.IsXboxCombo((ushort)buttons));

    [Theory]
    [InlineData(0x300u, true)]    // Share + Options
    [InlineData(0x100u, false)]
    [InlineData(0x200u, false)]
    public void PlayStation_combo_is_Share_and_Options_together(uint buttons, bool expected) => Assert.Equal(expected, QuitCombo.IsSonyCombo(buttons));

    [Fact]
    public void Quits_only_after_the_buttons_are_held_long_enough_and_only_once()
    {
        QuitCombo c = new(TimeSpan.FromSeconds(2));
        Assert.False(c.Update(true, T));
        Assert.False(c.Update(true, T.AddSeconds(1.9)));
        Assert.True(c.Update(true, T.AddSeconds(2.0)));
        Assert.False(c.Update(true, T.AddSeconds(3)));          // still held: no repeat
        Assert.False(c.Update(false, T.AddSeconds(4)));
        Assert.False(c.Update(true, T.AddSeconds(5)));          // released and pressed again: the clock restarts
        Assert.True(c.Update(true, T.AddSeconds(7)));
    }

    [Fact]
    public void A_brief_press_during_play_never_quits()
    {
        QuitCombo c = new();
        Assert.False(c.Update(true, T));
        Assert.False(c.Update(true, T.AddMilliseconds(500)));
        Assert.False(c.Update(false, T.AddMilliseconds(600)));
        Assert.False(c.Update(true, T.AddSeconds(10)));         // a fresh press, not a continuation
    }
}
