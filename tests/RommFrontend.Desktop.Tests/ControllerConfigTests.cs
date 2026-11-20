using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class ControllerConfigTests
{
    private sealed class FakePads(params GamepadInfo[] pads) : IPadProbe
    {
        public HashSet<PadControl> Held { get; } = [];
        public bool Navigation = true;
        public IReadOnlyList<GamepadInfo> Attached => pads;
        public GamepadInfo? Active => pads.FirstOrDefault();
        public IReadOnlySet<PadControl> Pressed(GamepadInfo pad) => Held.ToHashSet();
        public bool NavigationEnabled { set => Navigation = value; }
    }

    private static AppServices NewServices()
    {
        var root = Path.Combine(Path.GetTempPath(), "romm-pad-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return AppServices.CreateAt(root, Path.Combine(root, "settings.json"), null);
    }

    private static readonly GamepadInfo EightBitDo = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106);
    private static readonly GamepadInfo Dualshock = new("PS4 Controller", GamepadFamily.PlayStation, 0x054C, 0x05C4);

    private static (ControllerConfigDialog Dialog, AppServices Svc, FakePads Pads) Open(string platform = "snes", params GamepadInfo[] pads)
    {
        var svc = NewServices();
        var probe = new FakePads(pads);
        return (new ControllerConfigDialog(svc, platform, "Super Nintendo", probe, InputSource.Xbox), svc, probe);
    }

    private static void Press(ControllerConfigDialog d, params InputAction[] actions) { foreach (var a in actions) d.Handle(a); }

    [Fact]
    public void It_starts_on_the_controller_row_showing_the_pad_and_every_default()
    {
        Headless.Run(() =>
        {
            var (d, _, _) = Open("snes", EightBitDo);
            Assert.Equal(0, d.Row);
            Assert.Contains("XInput Controller", d.RowValues[0]);
            Assert.Equal("A · default", d.RowValues[1]);   // SNES A
            Assert.Equal("Nothing changed", d.RowValues[^1]);
        });
    }

    [Fact]
    public void Left_and_Right_step_a_control_through_the_pads_controls_and_save_each_change()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", EightBitDo);
            Press(d, InputAction.Down, InputAction.Right);   // SNES A: east -> west
            Assert.Equal(PadControl.West, svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));
            Assert.Equal("Y", d.RowValues[1]);
            Press(d, InputAction.Left);                       // back to the default
            Assert.Null(svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));   // the default is stored as no choice
            Assert.Equal("A · default", d.RowValues[1]);
        });
    }

    [Fact]
    public void Choosing_a_control_and_pressing_a_button_on_the_pad_assigns_it()
    {
        Headless.Run(() =>
        {
            var (d, svc, pads) = Open("snes", EightBitDo);
            pads.Held.Add(PadControl.South);                 // held when listening starts: not the answer
            Press(d, InputAction.Down, InputAction.Accept);
            Assert.True(d.Listening);
            Assert.False(pads.Navigation);                   // a press must not also move the highlight
            d.Listen();
            Assert.True(d.Listening);                        // still waiting: South was already held

            pads.Held.Clear();
            pads.Held.Add(PadControl.RightTrigger);
            d.Listen();
            Assert.False(d.Listening);
            Assert.False(pads.Navigation);                   // the press is still down: navigation waits for the release
            pads.Held.Clear();
            d.Listen();
            Assert.True(pads.Navigation);
            Assert.Equal(PadControl.RightTrigger, svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));
            Assert.Equal("ZR", d.RowValues[1]);
        });
    }

    [Fact]
    public void Back_while_listening_cancels_the_wait_and_keeps_the_screen_open()
    {
        Headless.Run(() =>
        {
            var (d, svc, pads) = Open("snes", EightBitDo);
            Press(d, InputAction.Down, InputAction.Accept, InputAction.Back);
            Assert.False(d.Listening);
            Assert.True(pads.Navigation);
            Assert.False(d.Result.IsCompleted);
            Assert.Null(svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));
            Press(d, InputAction.Back);
            Assert.True(d.Result.IsCompleted);
        });
    }


    [Fact]
    public void The_press_that_is_taken_as_the_answer_is_not_also_a_command_when_the_screen_is_done_listening()
    {
        Headless.Run(() =>
        {
            var (d, svc, pads) = Open("snes", EightBitDo);
            Press(d, InputAction.Down, InputAction.Accept);
            pads.Held.Add(PadControl.East);        // the pad's A button, which is Back in the app
            d.Listen();
            Assert.Equal(PadControl.East, svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a") ?? PadControl.East);
            Assert.False(d.Listening);
            Assert.False(pads.Navigation);          // still held: navigation stays off, or the press would close the screen

            d.Listen();
            Assert.False(pads.Navigation);
            pads.Held.Clear();                      // let go
            d.Listen();
            Assert.True(pads.Navigation);
            Assert.False(d.Result.IsCompleted);
        });
    }
    [Fact]
    public void Reset_puts_every_control_back_for_that_pad_only()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", EightBitDo);
            svc.Settings.SetControllerChoice(Dualshock.Key, Dualshock.Name, "snes", "a", PadControl.North);   // another pad's choice
            Press(d, InputAction.Down, InputAction.Right, InputAction.Down, InputAction.Right);
            Assert.Contains("2 changed", d.RowValues[^1]);

            Press(d, InputAction.Up);
            for (var i = 0; i < 20; i++) Press(d, InputAction.Down);   // to the last row
            Press(d, InputAction.Accept);
            Assert.Equal("Nothing changed", d.RowValues[^1]);
            Assert.Equal(PadControl.North, svc.Settings.ControllerChoice(Dualshock.Key, "snes", "a"));   // not touched
        });
    }


    [Fact]
    public void The_button_style_row_lets_the_player_override_how_the_pad_is_labelled()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", EightBitDo);
            for (var i = 0; i < 30; i++) Press(d, InputAction.Down);
            Press(d, InputAction.Up);   // the row above "Reset to defaults"
            var row = d.Row;
            Assert.Equal("Auto (Nintendo)", d.RowValues[row]);   // the rules call this 8BitDo a Nintendo-labelled pad

            Press(d, InputAction.Right);
            Assert.Equal("Xbox", d.RowValues[row]);
            Assert.Equal(InputSource.Xbox, svc.Settings.ControllerStyle(EightBitDo.Key));
            Assert.Equal("B · default", d.RowValues[1]);   // the SNES A button is the pad's east button, which the Xbox style calls B

            Press(d, InputAction.Right, InputAction.Right);
            Assert.Equal("Nintendo", d.RowValues[row]);
            Press(d, InputAction.Right);
            Assert.Equal("Auto (Nintendo)", d.RowValues[row]);
            Assert.Null(svc.Settings.ControllerStyle(EightBitDo.Key));

            Press(d, InputAction.Left);   // back round to the last style
            Assert.Equal("Nintendo", d.RowValues[row]);
            Press(d, InputAction.Options);
            Assert.Equal("Auto (Nintendo)", d.RowValues[row]);
            Assert.Equal("Nothing changed", d.RowValues[^1]);   // the style is not one of the platform's controls
        });
    }
    [Fact]
    public void The_options_button_puts_one_control_back_to_its_default()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", EightBitDo);
            Press(d, InputAction.Down, InputAction.Right, InputAction.Options);
            Assert.Null(svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));
        });
    }

    [Fact]
    public void Only_the_pad_in_use_is_set_up_even_with_others_connected_and_Left_Right_on_the_first_row_does_nothing()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", Dualshock, EightBitDo);   // the first is the one in use
            Assert.Contains("PS4 Controller", d.RowValues[0]);
            Press(d, InputAction.Right, InputAction.Left);           // on the pad row: no other pad to switch to
            Assert.Contains("PS4 Controller", d.RowValues[0]);
            Press(d, InputAction.Down, InputAction.Right);           // the PS4's A is changed
            Assert.Equal(PadControl.West, svc.Settings.ControllerChoice(Dualshock.Key, "snes", "a"));
            Assert.Null(svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));
        });
    }

    [Fact]
    public void A_pad_that_was_set_up_before_is_not_offered_when_it_is_not_connected()
    {
        Headless.Run(() =>
        {
            var svc = NewServices();
            svc.Settings.SetControllerChoice(EightBitDo.Key, EightBitDo.Name, "snes", "a", PadControl.North);
            var d = new ControllerConfigDialog(svc, "snes", "Super Nintendo", new FakePads(), InputSource.Xbox);
            Assert.Empty(d.RowValues);
            Assert.Equal(PadControl.North, svc.Settings.ControllerChoice(EightBitDo.Key, "snes", "a"));   // still remembered for when it is connected
        });
    }

    [Fact]
    public void With_no_pad_at_all_the_screen_says_so_and_closes_with_Back()
    {
        Headless.Run(() =>
        {
            var d = new ControllerConfigDialog(NewServices(), "snes", "Super Nintendo", new FakePads(), InputSource.Xbox);
            Assert.Empty(d.RowValues);
            Press(d, InputAction.Down, InputAction.Accept, InputAction.Back);
            Assert.True(d.Result.IsCompleted);
        });
    }

    [Fact]
    public void The_platforms_controller_is_drawn_with_only_the_controls_it_has()
    {
        Headless.Run(() =>
        {
            var (d, _, _) = Open("nes", EightBitDo);
            Assert.True(d.Theirs.Has("up"));
            Assert.True(d.Theirs.Has("a"));
            Assert.False(d.Theirs.Has("l2"));   // an NES pad has no triggers
        });
    }

    [Theory]
    [InlineData("nes")] [InlineData("snes")] [InlineData("n64")] [InlineData("genesis")] [InlineData("psx")] [InlineData("ps3")] [InlineData("atari2600")]
    public void Every_platform_builds_its_screen(string platform)
    {
        Headless.Run(() =>
        {
            var (d, _, _) = Open(platform, EightBitDo);
            Assert.Equal(PlatformControllers.For(platform).Slots.Count + 3, d.RowValues.Count);   // the pad, the controls, the button style and reset
        });
    }

    // ------------------------------------------------------------------ a picture of it, for the eye (only when asked)

    [Fact]
    public void A_picture_of_the_screen()
    {
        if (Environment.GetEnvironmentVariable("ROMM_CONTROLLER_SCREENSHOT") is not { Length: > 0 } dir) return;
        Headless.Run(() =>
        {
            foreach (var platform in new[] { "snes", "ps3", "n64" })
            {
                var svc = NewServices();
                svc.Settings.SetControllerChoice(EightBitDo.Key, EightBitDo.Name, platform, PlatformControllers.For(platform).Slots[0].Id, PadControl.RightTrigger);
                var dialog = new ControllerConfigDialog(svc, platform, platform, new FakePads(EightBitDo, Dualshock), InputSource.Xbox, platform == "wii" ? "Dolphin" : "xemu", platform == "wii");
                Press(dialog, InputAction.Down, InputAction.Down);
                var window = new Window { Width = 1600, Height = 900, Content = new Grid { Background = Avalonia.Media.Brushes.Black, Children = { dialog } } };
                window.Show();
                for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
                Directory.CreateDirectory(dir);
#pragma warning disable CS0618
                window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"controller-{platform}.png"));
#pragma warning restore CS0618
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("nes")] [InlineData("snes")] [InlineData("gb")] [InlineData("gbc")] [InlineData("gba")] [InlineData("n64")] [InlineData("genesis")]
    [InlineData("psx")] [InlineData("ps2")] [InlineData("ps3")] [InlineData("psp")] [InlineData("ngc")] [InlineData("wii")] [InlineData("nds")] [InlineData("3ds")]
    [InlineData("xbox")] [InlineData("xbox360")] [InlineData("atari2600")] [InlineData("sms")] [InlineData("gamegear")] [InlineData("sega32")] [InlineData("segacd")] [InlineData("dc")] [InlineData("jaguar")]
    public void Every_control_of_a_platforms_controller_is_drawn_on_it(string platform)
    {
        Headless.Run(() =>
        {
            var (d, _, _) = Open(platform, EightBitDo);
            foreach (var slot in PlatformControllers.For(platform).Slots)
                Assert.True(d.Theirs.Has(slot.Id), $"{platform}: {slot.Id} is not drawn");
        });
    }

    [Fact]
    public void The_Xbox_controllers_call_their_buttons_the_Xbox_way_round()
    {
        // an Xbox pad's A is at the bottom and its B at the right: the reverse of the names on a Nintendo pad
        foreach (var platform in new[] { "xbox", "xbox360" })
        {
            var controller = PlatformControllers.For(platform);
            Assert.Equal(PadControl.South, controller.Find("xa")!.Default);
            Assert.Equal("A", controller.Find("xa")!.Label);
            Assert.Equal(PadControl.East, controller.Find("xb")!.Default);
            Assert.Equal("B", controller.Find("xb")!.Label);
        }
        Assert.Equal(PadControl.East, PlatformControllers.For("snes").Find("a")!.Default);   // and a Nintendo pad's A is at the right
    }

    [Fact]
    public void The_original_Xbox_screen_has_invert_switches_after_its_controls_and_no_axis_rows()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("xbox", EightBitDo);
            var slots = PlatformControllers.For("xbox").Slots.Count;
            Assert.Equal(slots + 4 + 3, d.RowValues.Count);
            Assert.DoesNotContain(d.RowValues, v => v.Contains("Left trigger"));    // no trigger or stick direction to move
            Assert.Equal("Off", d.RowValues[slots + 1]);

            for (var i = 0; i < slots + 2; i++) Press(d, InputAction.Down);          // onto "Invert left stick Y"
            Press(d, InputAction.Accept);
            Assert.True(svc.Settings.ControllerToggle(EightBitDo.Key, "xbox", "invert_left_y"));
            Assert.Equal("On", d.RowValues[slots + 2]);
            Assert.Contains("1 changed", d.RowValues[^1]);

            Press(d, InputAction.Right);                                             // Left and Right turn it off again
            Assert.False(svc.Settings.ControllerToggle(EightBitDo.Key, "xbox", "invert_left_y"));

            Press(d, InputAction.Accept, InputAction.Down, InputAction.Down, InputAction.Down, InputAction.Down);   // on again, then to reset
            Press(d, InputAction.Accept);
            Assert.False(svc.Settings.ControllerToggle(EightBitDo.Key, "xbox", "invert_left_y"));
        });
    }

    [Fact]
    public void The_platforms_controller_shows_what_each_control_uses_and_marks_the_changed_ones()
    {
        Headless.Run(() =>
        {
            var (d, svc, _) = Open("snes", EightBitDo);
            Assert.Equal("A", d.Theirs.Caption("a"));                          // SNES A is on the 8BitDo's right button, which is printed A
            Assert.Equal("B", d.Theirs.Caption("b"));
            Assert.Equal(SpotState.Assigned, d.Theirs.StateOf("a"));

            Press(d, InputAction.Down, InputAction.Right);                       // A: on to the next control of the pad (the left button)
            Assert.Equal("Y", d.Theirs.Caption("a"));
            Assert.Equal(SpotState.Selected, d.Theirs.StateOf("a"));
            Assert.Contains("Y", d.Readout);
            Press(d, InputAction.Down);
            Assert.Equal(SpotState.Changed, d.Theirs.StateOf("a"));              // left behind, yellow
            Assert.Equal(SpotState.Selected, d.Theirs.StateOf("b"));
        });
    }
}
