using RommFrontend.Core.Emulators;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for Wii pointer menu.</summary>
public sealed class WiiPointerMenuTests
{
    [Fact]
    public void The_menu_offers_the_three_pointer_modes_with_the_current_one_ticked()
    {
        foreach (WiiPointerMode current in WiiPointerMenu.Modes)
        {
            IReadOnlyList<MenuEntry> entries = WiiPointerMenu.Entries(current);
            Assert.Equal(3, entries.Count);
            Assert.Equal(["Right stick", "Motion (move the controller)", "Motion, left/right reversed"], entries.Select(e => e.Label));
            Assert.Single(entries, e => e.Icon == "check");
            Assert.Equal("check", entries[Array.IndexOf(WiiPointerMenu.Modes, current)].Icon);   // the tick is on the current mode
        }
    }

    [Fact]
    public void Choices_map_back_to_the_modes_in_the_order_they_are_shown()
    {
        Assert.Equal([WiiPointerMode.RightStick, WiiPointerMode.Motion, WiiPointerMode.MotionReversed], WiiPointerMenu.Modes);
    }

    [Theory]
    [InlineData("wii", true)]
    [InlineData("Wii", true)]
    [InlineData("nintendo-wii", true)]
    [InlineData("ngc", false)]
    [InlineData("wiiu", false)]
    [InlineData("snes", false)]
    [InlineData(null, false)]
    public void Only_wii_games_get_the_pointer_setting(string? slug, bool expected)
    {
        Assert.Equal(expected, WiiPointerMenu.IsWii(slug));
    }

    [Fact]
    public void The_value_beside_the_row_is_short_enough_to_fit()
    {
        foreach (WiiPointerMode mode in WiiPointerMenu.Modes) Assert.InRange(WiiPointerMenu.Value(mode).Length, 1, 20);
    }
}
