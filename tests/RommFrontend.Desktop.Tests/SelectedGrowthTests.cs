using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for selected growth.</summary>
public class SelectedGrowthTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(300)]
    [InlineData(1200)]
    [InlineData(2880)]
    [InlineData(7000)]
    public void The_selected_card_never_grows_past_the_room_left_for_it(double width)
    {
        double grownBy = Math.Max(width, 200) * (GamesView.SelectedGrowth(width) - 1);
        Assert.InRange(grownBy, 13.9, 14.1);   // the list leaves 26 pixels for the growth and the ring
    }
}
