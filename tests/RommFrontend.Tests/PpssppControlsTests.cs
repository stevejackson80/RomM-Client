using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>PPSSPP's controls.ini, with the codes PPSSPP wrote itself for an 8BitDo pad (device 20) and for a DualShock 4 (device 10).</summary>
public sealed class PpssppControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-ppsspp-" + Guid.NewGuid().ToString("N"));
    private string ControlsFile => Path.Combine(_root, "controls.ini");

    public PpssppControlsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static readonly GamepadInfo Xbox = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, "0300fa67c82d00000631000014017801", "");
    private static readonly GamepadInfo Ps4 = new("PS4 Controller", GamepadFamily.PlayStation, 0x054C, 0x05C4);

    // PPSSPP's file after "reset to default" with a DualShock 4 connected
    private const string Ds4 =
        "[ControlMapping]\nUp = 10-19\nDown = 10-20\nLeft = 10-21\nRight = 10-22\nCircle = 10-190\nCross = 10-189\nSquare = 10-191\nTriangle = 10-188\n" +
        "Start = 10-197\nSelect = 10-196\nL = 10-194\nR = 10-195\nAn.Up = 10-4003\nAn.Down = 10-4002\nAn.Left = 10-4001\nAn.Right = 10-4000\n" +
        "Fast-forward = 1-61\nPause = 10-109,10-104,10-4034,1-111\nAnalog speed = 10-4036\n";

    private LaunchContext With(AppSettings settings, GamepadInfo pad, EmulatorHost? host = null) => new()
    {
        RomPath = Path.Combine(_root, "game.iso"), InstallDir = _root, ExePath = Path.Combine(_root, "ppsspp.exe"),
        PlatformSlug = "psp", BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows, Gamepad = pad,
        Controls = ControllerMap.For(settings, pad, "psp"), ControlsCustomised = ControllerMap.Changed(settings, pad, "psp") > 0,
    };

    private static AppSettings Choose(GamepadInfo pad, params (string Slot, PadControl Control)[] choices)
    {
        AppSettings s = new();
        foreach ((string? slot, PadControl control) in choices) s.SetControllerChoice(pad.Key, pad.Name, "psp", slot, control);
        return s;
    }

    private string Launch(AppSettings settings, GamepadInfo pad, EmulatorHost? host = null)
    {
        PpssppControls.Apply(With(settings, pad, host), ControlsFile);
        return File.Exists(ControlsFile) ? File.ReadAllText(ControlsFile).Replace("\r\n", "\n") : "";
    }

    private static string? Value(string text, string name) =>
        text.Split('\n').Select(l => l.Split(" = ", 2)).Where(p => p.Length == 2 && p[0] == name).Select(p => p[1]).FirstOrDefault();

    [Fact]
    public void With_no_file_every_control_is_written_for_the_pad_in_use()
    {
        string text = Launch(new AppSettings(), Xbox);
        Assert.Equal("20-96", Value(text, "Cross"));
        Assert.Equal("20-109", Value(text, "Select"));
        Assert.Equal("20-108", Value(text, "Start"));
        Assert.Equal("20-4002", Value(text, "An.Up"));       // the left stick, as PPSSPP wrote it for the 8BitDo
        Assert.Equal("20-4003", Value(text, "An.Down"));
        Assert.Equal("20-4001", Value(text, "An.Left"));
        Assert.Equal("20-4000", Value(text, "An.Right"));
        Assert.Equal(16, text.Split('\n').Count(l => l.Contains(" = ")));
    }

    [Fact]
    public void The_analogue_stick_moved_to_the_right_stick_is_written_for_an_Xbox_style_pad()
    {
        string text = Launch(Choose(Xbox, ("ls_up", PadControl.RightStickUp), ("ls_down", PadControl.RightStickDown), ("ls_left", PadControl.RightStickLeft), ("ls_right", PadControl.RightStickRight)), Xbox);
        Assert.Equal("20-4028", Value(text, "An.Up"));       // as PPSSPP wrote it when the 8BitDo's right stick was chosen
        Assert.Equal("20-4029", Value(text, "An.Down"));
        Assert.Equal("20-4023", Value(text, "An.Left"));
        Assert.Equal("20-4022", Value(text, "An.Right"));
    }

    [Fact]
    public void The_analogue_stick_moved_to_the_right_stick_is_written_for_a_PS4_pad_too_in_place_of_its_own_part()
    {
        File.WriteAllText(ControlsFile, Ds4);
        string text = Launch(Choose(Ps4, ("ls_up", PadControl.RightStickUp), ("ls_down", PadControl.RightStickDown), ("ls_left", PadControl.RightStickLeft), ("ls_right", PadControl.RightStickRight)), Ps4);
        Assert.Equal("10-4025", Value(text, "An.Up"));        // as PPSSPP wrote it for a DualShock 4 (not the left stick's 10-4003)
        Assert.Equal("10-4024", Value(text, "An.Down"));
        Assert.Equal("10-4023", Value(text, "An.Left"));
        Assert.Equal("10-4022", Value(text, "An.Right"));
        Assert.Equal("10-189", Value(text, "Cross"));         // the rest is as PPSSPP had it
        Assert.Equal("1-61", Value(text, "Fast-forward"));
        Assert.Equal("10-109,10-104,10-4034,1-111", Value(text, "Pause"));
    }

    [Fact]
    public void A_swap_of_Select_and_Start_is_written_and_unwritten_with_the_screen()
    {
        string swapped = Launch(Choose(Xbox, ("select", PadControl.Start), ("start", PadControl.Back)), Xbox);
        Assert.Equal("20-108", Value(swapped, "Select"));
        Assert.Equal("20-109", Value(swapped, "Start"));

        string back = Launch(new AppSettings(), Xbox);          // the controls were reset on the screen
        Assert.Equal("20-109", Value(back, "Select"));
        Assert.Equal("20-108", Value(back, "Start"));
    }

    [Fact]
    public void Both_pads_are_in_the_file_when_both_have_been_used_and_each_launch_follows_the_pad_in_use()
    {
        File.WriteAllText(ControlsFile, Ds4);
        string xbox = Launch(new AppSettings(), Xbox);
        Assert.Equal("20-96,10-189", Value(xbox, "Cross"));
        Assert.Equal("20-4002,10-4003", Value(xbox, "An.Up"));
        string ps4 = Launch(new AppSettings(), Ps4);
        Assert.Equal("10-189,20-96", Value(ps4, "Cross"));    // both pads still have it
        Assert.Equal("1-61", Value(ps4, "Fast-forward"));
    }

    [Fact]
    public void Triggers_and_stick_directions_can_drive_buttons_and_the_other_way_round()
    {
        string text = Launch(Choose(Xbox, ("l1", PadControl.LeftTrigger), ("r1", PadControl.RightTrigger), ("cross", PadControl.LeftStickUp), ("ls_up", PadControl.DPadUp)), Xbox);
        Assert.Equal("20-4034", Value(text, "L"));
        Assert.Equal("20-4036", Value(text, "R"));
        Assert.Equal("20-4002", Value(text, "Cross"));
        Assert.Equal("20-19", Value(text, "An.Up"));
    }

    [Fact]
    public void A_pad_PPSSPP_is_not_set_up_for_here_and_Linux_leave_the_file_as_it_is()
    {
        File.WriteAllText(ControlsFile, Ds4);
        GamepadInfo other = new("Some Pad", GamepadFamily.Other, 1, 2);
        Assert.Equal(Ds4, Launch(Choose(other, ("cross", PadControl.East)), other));
        Assert.Equal(Ds4, Launch(Choose(Xbox, ("cross", PadControl.East)), Xbox, EmulatorHost.Linux));
    }

    [Fact]
    public void The_extra_files_an_earlier_version_left_beside_it_are_deleted()
    {
        File.WriteAllText(ControlsFile, Ds4);
        foreach (string? name in new[] { "controls.romm-base.ini", "controls.romm-written.ini" }) File.WriteAllText(Path.Combine(_root, name), "x");
        Launch(new AppSettings(), Xbox);
        Assert.Empty(Directory.GetFiles(_root, "controls.romm-*"));
    }

    // ------------------------------------------------------------------ PPSSPP's own controls that share a binding

    [Fact]
    public void Putting_the_bumpers_on_the_triggers_takes_the_triggers_off_Pause_and_Analog_speed()
    {
        File.WriteAllText(ControlsFile, Ds4);
        string text = Launch(Choose(Ps4, ("l1", PadControl.LeftTrigger), ("r1", PadControl.RightTrigger)), Ps4);
        Assert.Equal("10-4034", Value(text, "L"));
        Assert.Equal("10-4036", Value(text, "R"));
        Assert.Equal("10-109,10-104,1-111", Value(text, "Pause"));     // the trigger's binding is gone, as PPSSPP leaves it when asked to remove it
        Assert.Equal("", Value(text, "Analog speed"));                  // and nothing is left on it
        Assert.Equal("1-61", Value(text, "Fast-forward"));              // not in conflict: untouched
    }

    [Fact]
    public void An_Xbox_style_pad_with_no_file_gets_lines_for_Pause_and_Fast_forward_without_the_triggers()
    {
        string text = Launch(Choose(Xbox, ("l1", PadControl.LeftTrigger), ("r1", PadControl.RightTrigger)), Xbox);
        Assert.Equal("20-4034", Value(text, "L"));
        Assert.Equal("1-111", Value(text, "Pause"));                    // PPSSPP's default Pause (left trigger, Esc) without the trigger
        Assert.Equal("1-61", Value(text, "Fast-forward"));
    }

    [Fact]
    public void With_nothing_in_conflict_the_other_controls_are_not_touched_or_created()
    {
        string text = Launch(new AppSettings(), Xbox);
        Assert.Null(Value(text, "Pause"));
        Assert.Null(Value(text, "Fast-forward"));
        File.WriteAllText(ControlsFile, Ds4);
        string ds4 = Launch(new AppSettings(), Ps4);
        Assert.Equal("10-109,10-104,10-4034,1-111", Value(ds4, "Pause"));
    }
}
