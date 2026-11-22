using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for controller test dialog.</summary>
public sealed class ControllerTestDialogTests
{
    /// <summary>A pad reader that returns what the test sets instead of reading a real pad.</summary>
    private sealed class FakeReader(PadDetails details) : IJoystickReader
    {
        public PadSnapshot Next = PadSnapshot.Empty;
        public bool Disposed;
        public PadDetails Details => details;
        public PadSnapshot Read() => Next;
        public void Dispose() => Disposed = true;
    }

    private static readonly PadDetails Xbox = new(
        "XInput Controller", "0300fa67c82d00000631000014017801", 0x2DC8, 0x3106, 0x0114, true, "Xbox One", 1, 4, 3, 1,
        "0300fa67c82d00000631000014017801,*,a:b0,platform:Windows,", "SDL 3.4.0");

    private static PadSnapshot Look(PadControl[]? controls = null, bool[]? buttons = null, short[]? axes = null, byte[]? hats = null) =>
        new(new HashSet<PadControl>(controls ?? []), new short[6], buttons ?? [false, false, false, false], axes ?? [0, 0, 0], hats ?? [0]);

    /// <summary>A clock the test moves by hand.</summary>
    private sealed class Clock { public TimeSpan Now; }

    private static (ControllerTestDialog Dialog, FakeReader Reader, Clock Clock) Open(PadDetails? details = null)
    {
        FakeReader reader = new(details ?? Xbox);
        Clock clock = new();
        return (new ControllerTestDialog(reader, "XInput Controller  (2dc8:3106)", InputSource.Xbox, () => clock.Now), reader, clock);
    }

    [Fact]
    public void Controls_light_up_when_held_and_stay_marked_once_seen()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            Assert.All(d.ChipColours, c => Assert.Equal("unseen", c));

            reader.Next = Look([PadControl.South]);
            clock.Now = TimeSpan.FromSeconds(1);
            d.Poll();
            Assert.Equal(1, d.ChipColours.Count(c => c == "now"));

            reader.Next = Look();
            clock.Now = TimeSpan.FromSeconds(1.2);
            d.Poll();
            Assert.Equal(1, d.ChipColours.Count(c => c == "seen"));
            Assert.Equal(0, d.ChipColours.Count(c => c == "now"));
            Assert.Contains("Controls 1 of 25", d.Progress);
            d.Finish();
        });
    }

    [Fact]
    public void The_progress_counts_raw_buttons_axes_and_hats()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            reader.Next = Look(buttons: [true, true, false, false], axes: [0, 30000, 0], hats: [2]);
            d.Poll();
            reader.Next = Look(buttons: [false, false, false, false], axes: [0, -30000, 0], hats: [0]);
            clock.Now = TimeSpan.FromSeconds(0.5);
            d.Poll();
            Assert.Contains("Raw buttons 2 of 4", d.Progress);
            Assert.Contains("axes 1 of 3", d.Progress);
            Assert.Contains("hats 1 of 1", d.Progress);
            d.Finish();
        });
    }

    [Fact]
    public void Holding_a_button_for_four_seconds_finishes_the_test_after_counting_down()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            reader.Next = Look(buttons: [true, false, false, false]);
            d.Poll();
            Assert.False(d.Finished);
            clock.Now = TimeSpan.FromSeconds(2);
            d.Poll();
            Assert.Contains("Keep holding to finish", d.HoldText);
            Assert.Contains("2", d.HoldText);
            clock.Now = TimeSpan.FromSeconds(3.9);
            d.Poll();
            Assert.False(d.Finished);
            clock.Now = TimeSpan.FromSeconds(4.1);
            d.Poll();
            Assert.True(d.Finished);
            Assert.Same(d.Capture, d.Result.Result);
        });
    }

    [Fact]
    public void Letting_go_before_that_starts_the_count_again()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            reader.Next = Look(buttons: [true, false, false, false]);
            d.Poll();
            clock.Now = TimeSpan.FromSeconds(3);
            d.Poll();
            reader.Next = Look();
            clock.Now = TimeSpan.FromSeconds(3.1);
            d.Poll();
            Assert.Equal("", d.HoldText);
            reader.Next = Look(buttons: [false, true, false, false]);
            clock.Now = TimeSpan.FromSeconds(5);
            d.Poll();
            clock.Now = TimeSpan.FromSeconds(8);
            d.Poll();
            Assert.False(d.Finished);       // three seconds into the second hold
            d.Finish();
        });
    }

    [Fact]
    public void A_stick_held_over_does_not_count_as_a_button_held()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            reader.Next = Look([PadControl.LeftStickLeft, PadControl.LeftTrigger], axes: [-30000, 0, 0]);
            d.Poll();
            clock.Now = TimeSpan.FromSeconds(10);
            d.Poll();
            Assert.False(d.Finished);
            d.Finish();
        });
    }

    [Fact]
    public void Enter_or_Escape_from_the_keyboard_finishes_it_and_the_controllers_own_presses_are_ignored_as_commands()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader _, Clock _) = Open();
            Assert.True(d.Handle(InputAction.Left));
            Assert.False(d.Finished);
            d.Handle(InputAction.Back);
            Assert.True(d.Finished);

            (ControllerTestDialog? e, FakeReader _, Clock _) = Open();
            e.Handle(InputAction.Accept);
            Assert.True(e.Finished);
        });
    }

    [Fact]
    public void A_device_that_is_not_a_gamepad_shows_only_its_raw_parts()
    {
        Headless.Run(() =>
        {
            PadDetails raw = Xbox with { IsGamepad = false, GamepadType = "", Mapping = "" };
            (ControllerTestDialog? d, FakeReader? reader, Clock _) = Open(raw);
            Assert.Empty(d.ChipColours);                  // no gamepad controls to show
            reader.Next = Look(buttons: [true, false, false, false]);
            d.Poll();
            Assert.Contains("Raw buttons 1 of 4", d.Progress);
            d.Finish();
        });
    }

    [Fact]
    public void The_capture_the_dialog_hands_back_identifies_the_device()
    {
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock _) = Open();
            reader.Next = Look([PadControl.East], buttons: [false, true, false, false]);
            d.Poll();
            d.Finish();
            string text = d.Result.Result.ReportText();
            Assert.Contains("UID (SDL GUID): 0300fa67c82d00000631000014017801", text);
            Assert.Contains("Name: XInput Controller", text);
            Assert.Contains("Right button: pressed 1 time(s)", text);
            Assert.Contains("button 1: pressed 1 time(s)", text);
        });
    }

    private static List<string> Texts(ControllerTestDialog d)
    {
        Window window = new() { Width = 1600, Height = 900, Content = d };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        List<string> texts = d.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        window.Content = null;
        window.Close();
        return texts;
    }

    [Fact]
    public void A_pad_the_database_knows_is_named_and_controls_it_lacks_are_dimmed_and_not_counted()
    {
        Headless.Run(() =>
        {
            KnownController known = new("03000000c82d00000631000014010000", "8BitDo Ultimate", "Windows", "a:b0,b:b1,x:b3,y:b4,leftx:a0,lefty:a1,platform:Windows,", true);
            (ControllerTestDialog? d, FakeReader _, Clock _) = Open(Xbox with { Known = known });
            List<string> texts = Texts(d);
            Assert.Contains(texts, t => t.StartsWith("Known as: 8BitDo Ultimate"));
            Assert.Equal(25 - known.Controls.Count, d.AbsentChips);
            Assert.Contains($"Controls 0 of {known.Controls.Count}", d.Progress);
            d.Finish();

            (ControllerTestDialog? unknown, FakeReader _, Clock _) = Open();
            Assert.Contains("Not in the controller database", Texts(unknown));
            Assert.Equal(0, unknown.AbsentChips);
            unknown.Finish();
        });
    }

    // ------------------------------------------------------------------ a picture of it, for the eye (only when asked)

    [Fact]
    public void A_picture_of_the_test()
    {
        if (Environment.GetEnvironmentVariable("ROMM_CONTROLLER_SCREENSHOT") is not { Length: > 0 } dir) return;
        Headless.Run(() =>
        {
            (ControllerTestDialog? d, FakeReader? reader, Clock? clock) = Open();
            reader.Next = Look([PadControl.South, PadControl.DPadUp], buttons: [true, true, false, false], axes: [0, 30000, 0], hats: [1]);
            d.Poll();
            reader.Next = Look([PadControl.LeftTrigger], buttons: [false, true, false, false], axes: [0, -30000, 0], hats: [0]);
            clock.Now = TimeSpan.FromSeconds(1);
            d.Poll();
            Window window = new() { Width = 1600, Height = 900, Content = new Grid { Background = Avalonia.Media.Brushes.Black, Children = { d } } };
            window.Show();
            for (int i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            Directory.CreateDirectory(dir);
#pragma warning disable CS0618
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, "controller-test.png"));
#pragma warning restore CS0618
            window.Close();
            d.Finish();
        });
    }

    // ------------------------------------------------------------------ the real joysticks (only when asked: needs controllers connected)

    [Fact]
    public void The_real_joysticks_can_be_listed_opened_and_read()
    {
        if (Environment.GetEnvironmentVariable("ROMM_REAL_PADS") is not { Length: > 0 }) return;
        using (GamepadInput pads = new(() => true))
        {
            if (!pads.Start()) return;
            StringBuilder report = new();
            foreach (JoystickEntry joystick in pads.Joysticks())
            {
                using (IJoystickReader? reader = pads.Open(joystick))
                {
                    Assert.NotNull(reader);
                    ControllerCapture capture = new(reader!.Details);
                    capture.Update(reader.Read(), TimeSpan.Zero);
                    report.AppendLine(capture.ReportText().Split('\n').Take(9).Aggregate((a, b) => a + "\n" + b));
                    Assert.Equal(32, reader.Details.Guid.Length);
                    Assert.False(string.IsNullOrEmpty(reader.Details.Name));
                }
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "romm-real-pads.txt"), report.ToString());
        }
    }

    [Fact]
    public void A_joystick_SDL_did_not_know_but_the_database_lists_is_a_gamepad_once_the_pads_start_and_is_marked_so()
    {
        if (Environment.GetEnvironmentVariable("ROMM_REAL_PADS") is not { Length: > 0 }) return;
        using (GamepadInput pads = new(() => true))
        {
            if (!pads.Start()) return;
            List<GamepadInfo> fromDatabase = pads.Attached.Where(p => p.FromDatabase).ToList();
            foreach (GamepadInfo pad in fromDatabase)
            {
                Assert.NotEmpty(pad.Mapping);                                                                  // SDL has it as a gamepad now
                Assert.NotNull(RommFrontend.Core.Controllers.ControllerDb.Default.SdlMappingFor(pad.Guid));    // and the database really lists this very device
            }
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "romm-real-pads-db.txt"), string.Join("\n", fromDatabase.Select(p => $"{p.Name} ({p.VendorId:x4}:{p.ProductId:x4})")));
        }
    }

    [Fact]
    public void A_mapping_line_given_to_SDL_turns_a_joystick_it_did_not_know_into_a_gamepad()
    {
        if (Environment.GetEnvironmentVariable("ROMM_REAL_PADS") is not { Length: > 0 }) return;
        using (GamepadInput pads = new(() => true))
        {
            if (!pads.Start()) return;
            uint? unknown = Sdl.Joysticks().Where(id => !Sdl.IsGamepad(id)).Select(id => (uint?)id).FirstOrDefault();
            if (unknown is not { } device) return;                                   // every joystick connected is already a gamepad: nothing to turn into one

            string line = $"{Sdl.JoystickGuid(device)},Test device,a:b0,b:b1,platform:Windows,";
            Assert.True(Sdl.AddMapping(line) >= 0);
            Assert.True(Sdl.IsGamepad(device));
        }
    }
}
