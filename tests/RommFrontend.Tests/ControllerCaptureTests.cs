using RommFrontend.Core.Controllers;

namespace RommFrontend.Tests;

/// <summary>Tests for controller capture.</summary>
public sealed class ControllerCaptureTests
{
    private static PadDetails Details(bool gamepad = true) => new(
        "XInput Controller", "0300fa67c82d00000631000014017801", 0x2DC8, 0x3106, 0x0114, gamepad, gamepad ? "Xbox One" : "", 1, 4, 3, 1,
        gamepad ? "0300fa67c82d00000631000014017801,*,a:b0,b:b1,platform:Windows," : "", "SDL 3.4.0");

    private static PadSnapshot Look(PadControl[]? controls = null, bool[]? buttons = null, short[]? axes = null, byte[]? hats = null, short[]? gamepadAxes = null) =>
        new(new HashSet<PadControl>(controls ?? []), gamepadAxes ?? new short[6], buttons ?? [false, false, false, false], axes ?? [0, 0, 0], hats ?? [0]);

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_control_counts_when_it_is_pressed_and_again_only_after_it_has_been_let_go()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        capture.Update(Look([PadControl.South]), At(0.5));
        capture.Update(Look([PadControl.South]), At(0.6));       // still held: not a second press
        capture.Update(Look(), At(0.7));
        capture.Update(Look([PadControl.South]), At(0.9));
        Assert.Equal(2, capture.Presses[PadControl.South]);
        Assert.Equal(1, capture.ControlsSeen);
        Assert.True(capture.Seen(PadControl.South));
        Assert.False(capture.Seen(PadControl.North));
    }

    [Fact]
    public void Raw_buttons_axes_and_hats_are_tracked_separately_from_the_gamepad_controls()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        capture.Update(Look(buttons: [false, true, false, false], axes: [0, 30000, 0], hats: [2]), At(1));
        capture.Update(Look(buttons: [false, false, false, false], axes: [0, -30000, 0], hats: [0]), At(2));
        capture.Update(Look(hats: [8]), At(3));

        Assert.True(capture.ButtonSeen(1));
        Assert.False(capture.ButtonSeen(0));
        Assert.Equal(1, capture.RawButtonsSeen);
        Assert.True(capture.AxisMoved(1));
        Assert.False(capture.AxisMoved(0));
        Assert.Equal(1, capture.RawAxesMoved);
        Assert.Equal((short)-30000, capture.AxisRange(1).Min);
        Assert.Equal((short)30000, capture.AxisRange(1).Max);
        Assert.Equal(2 | 8, capture.HatMask(0));                   // right and left were seen
        Assert.Equal(1, capture.HatsSeen);
    }

    [Fact]
    public void The_log_lists_what_happened_in_the_order_it_happened_with_the_time()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        capture.Update(Look([PadControl.East], buttons: [false, true, false, false]), At(1.25));
        capture.Update(Look(axes: [0, 0, 25000]), At(2));
        Assert.Contains("+1.25s Right button pressed", capture.Log);
        Assert.Contains("+1.25s raw button 1 pressed", capture.Log);
        Assert.Contains("+2.00s raw axis 2 went up to 25000", capture.Log);
        Assert.True(capture.Log.ToList().IndexOf("+1.25s Right button pressed") < capture.Log.ToList().IndexOf("+2.00s raw axis 2 went up to 25000"));
    }

    [Fact]
    public void An_axis_is_logged_once_each_way_not_every_time_it_is_read()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        for (int i = 1; i <= 20; i++) capture.Update(Look(axes: [20000, 0, 0]), At(i * 0.01));
        Assert.Single(capture.Log, l => l.Contains("raw axis 0 went up"));
    }

    [Fact]
    public void The_log_is_cut_at_a_limit_so_a_report_stays_small()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        for (int i = 0; i < 800; i++) capture.Update(Look(buttons: [i % 2 == 0, false, false, false]), At(i * 0.01));
        Assert.Equal(ControllerCapture.MaxLog + 1, capture.Log.Count);
        Assert.EndsWith("not listed)", capture.Log[^1]);
    }

    [Fact]
    public void The_report_names_the_device_by_its_UID_and_name_and_says_what_was_not_seen()
    {
        ControllerCapture capture = new(Details());
        capture.Update(Look(), At(0));
        capture.Update(Look([PadControl.South, PadControl.DPadUp], buttons: [true, false, false, false], hats: [1], axes: [0, 0, 0], gamepadAxes: [0, 0, 0, 0, 30000, 0]), At(1));
        string text = capture.ReportText();

        Assert.Contains("Name: XInput Controller", text);
        Assert.Contains("UID (SDL GUID): 0300fa67c82d00000631000014017801", text);
        Assert.Contains("USB vendor:product: 2dc8:3106", text);
        Assert.Contains("recognised as a gamepad, type Xbox One", text);
        Assert.Contains("Raw: 4 buttons, 3 axes, 1 hats", text);
        Assert.Contains("SDL mapping: 0300fa67", text);
        Assert.Contains("2 of 25 seen", text);
        Assert.Contains("Bottom button: pressed 1 time(s)", text);
        Assert.Contains("Top button: NOT SEEN", text);
        Assert.Contains("left trigger: from 0 to 30000", text);
        Assert.Contains("button 0: pressed 1 time(s)", text);
        Assert.Contains("button 3: NOT SEEN", text);
        Assert.Contains("axis 1: from 0 to 0 (at rest 0) NOT MOVED", text);
        Assert.Contains("hat 0: up", text);
        Assert.Contains("WHAT HAPPENED, IN ORDER", text);
    }

    [Fact]
    public void A_device_SDL_does_not_know_as_a_gamepad_is_reported_as_such()
    {
        ControllerCapture capture = new(Details(gamepad: false));
        capture.Update(Look(), At(0));
        string text = capture.ReportText();
        Assert.Contains("NOT recognised as a gamepad", text);
        Assert.DoesNotContain("SDL mapping", text);
    }

    [Fact]
    public void Before_anything_has_been_read_the_report_still_names_the_device()
    {
        string text = new ControllerCapture(Details()).ReportText();
        Assert.Contains("UID (SDL GUID)", text);
    }
}
