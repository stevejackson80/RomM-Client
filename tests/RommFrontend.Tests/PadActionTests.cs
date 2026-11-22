using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for pad action.</summary>
public sealed class PadActionTests
{
    private static HashSet<InputAction> Actions(PadState state)
    {
        HashSet<InputAction> set = new();
        PadMapper.Map(state, set);
        return set;
    }

    [Fact]
    public void Face_buttons_and_shoulders_map_by_position_so_one_layout_serves_every_pad()
    {
        Assert.Equal([InputAction.Accept], Actions(new PadState(South: true)));
        Assert.Equal([InputAction.Back], Actions(new PadState(East: true)));
        Assert.Equal([InputAction.Search], Actions(new PadState(West: true)));
        Assert.Equal([InputAction.Options], Actions(new PadState(North: true)));
        Assert.Equal([InputAction.Menu], Actions(new PadState(Start: true)));
        Assert.Equal([InputAction.PageLeft, InputAction.PageRight], Actions(new PadState(LeftShoulder: true, RightShoulder: true)).Order());
    }

    [Fact]
    public void The_dpad_and_the_left_stick_both_move_but_a_gentle_stick_does_nothing()
    {
        Assert.Equal([InputAction.Up], Actions(new PadState(Up: true)));
        Assert.Equal([InputAction.Left], Actions(new PadState(StickX: -30000)));
        Assert.Equal([InputAction.Down], Actions(new PadState(StickY: -30000)));
        Assert.Empty(Actions(new PadState(StickX: 8000, StickY: -8000)));    // inside the dead zone
    }

    [Fact]
    public void The_right_trigger_is_the_soundtrack_button_and_a_light_touch_is_ignored()
    {
        Assert.Contains(InputAction.Soundtrack, Actions(new PadState(RightTrigger: 30000)));
        Assert.Empty(Actions(new PadState(RightTrigger: 5000)));
    }

    [Fact]
    public void Back_and_start_together_are_the_quit_chord_but_neither_alone_is()
    {
        Assert.True(PadMapper.IsQuitChord(new PadState(Back: true, Start: true)));
        Assert.False(PadMapper.IsQuitChord(new PadState(Start: true)));
        Assert.False(PadMapper.IsQuitChord(new PadState(Back: true)));
    }

    [Fact]
    public void A_held_direction_fires_at_once_then_after_a_delay_then_steadily()
    {
        ActionRepeater repeater = new();
        HashSet<InputAction> held = new() { InputAction.Down };
        DateTime t0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal([InputAction.Down], repeater.Update(held, t0));                                  // the press
        Assert.Empty(repeater.Update(held, t0 + TimeSpan.FromMilliseconds(200)));                     // still waiting
        Assert.Equal([InputAction.Down], repeater.Update(held, t0 + ActionRepeater.RepeatDelay));     // first repeat
        Assert.Empty(repeater.Update(held, t0 + ActionRepeater.RepeatDelay + TimeSpan.FromMilliseconds(30)));
        Assert.Equal([InputAction.Down], repeater.Update(held, t0 + ActionRepeater.RepeatDelay + ActionRepeater.RepeatRate));
    }

    [Fact]
    public void Accept_fires_once_per_press_and_a_new_press_fires_again()
    {
        ActionRepeater repeater = new();
        HashSet<InputAction> held = new() { InputAction.Accept };
        DateTime t0 = DateTime.UtcNow;

        Assert.Equal([InputAction.Accept], repeater.Update(held, t0));
        Assert.Empty(repeater.Update(held, t0 + TimeSpan.FromSeconds(5)));                            // holding A does not repeat

        Assert.Empty(repeater.Update(new HashSet<InputAction>(), t0 + TimeSpan.FromSeconds(6)));       // released
        Assert.Equal([InputAction.Accept], repeater.Update(held, t0 + TimeSpan.FromSeconds(7)));       // pressed again
    }
}
