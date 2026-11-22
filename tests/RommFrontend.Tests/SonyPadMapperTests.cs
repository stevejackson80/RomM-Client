using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for Sony pad mapper.</summary>
public sealed class SonyPadMapperTests
{
    private static HashSet<RommFrontend.Core.Input.InputAction> Map(uint buttons = 0, uint pov = 0xFFFF, uint x = 32767, uint y = 32767)
    {
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(buttons, pov, x, y, set);
        return set;
    }

    [Fact] public void Idle_pad_produces_no_input() => Assert.Empty(Map());

    [Theory]
    [InlineData(0u, RommFrontend.Core.Input.InputAction.Up)]
    [InlineData(9000u, RommFrontend.Core.Input.InputAction.Right)]
    [InlineData(18000u, RommFrontend.Core.Input.InputAction.Down)]
    [InlineData(27000u, RommFrontend.Core.Input.InputAction.Left)]
    public void Dpad_cardinals(uint pov, RommFrontend.Core.Input.InputAction expected) =>
        Assert.Equal([expected], Map(pov: pov));

    [Fact]
    public void Dpad_diagonal_presses_both_directions()
    {
        HashSet<InputAction> a = Map(pov: 4500);
        Assert.Contains(RommFrontend.Core.Input.InputAction.Up, a);
        Assert.Contains(RommFrontend.Core.Input.InputAction.Right, a);
    }

    [Fact]
    public void Face_buttons_map_cross_accept_circle_back()
    {
        Assert.Equal([RommFrontend.Core.Input.InputAction.Accept], Map(buttons: 1u << 1));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Back], Map(buttons: 1u << 2));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Search], Map(buttons: 1u << 0));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Options], Map(buttons: 1u << 3));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Menu], Map(buttons: 1u << 9));
    }

    [Fact]
    public void Shoulders_page_and_left_stick_navigates()
    {
        Assert.Equal([RommFrontend.Core.Input.InputAction.PageLeft], Map(buttons: 1u << 4));
        Assert.Equal([RommFrontend.Core.Input.InputAction.PageRight], Map(buttons: 1u << 5));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Up], Map(y: 0));
        Assert.Equal([RommFrontend.Core.Input.InputAction.Right], Map(x: 65535));
        Assert.Empty(Map(x: 32767 + 5000, y: 32767 - 5000)); // inside the deadzone
    }
}
