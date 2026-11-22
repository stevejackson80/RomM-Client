using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>xemu, PPSSPP and Xenia, and SDL's mapping line that Xenia is given.</summary>
public sealed class ControllerRemainingEmulatorsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-map2-" + Guid.NewGuid().ToString("N"));

    public ControllerRemainingEmulatorsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string Guid8 = "0300fa67c82d00000631000014017801";

    private const string EightBitDoMapping =
        "0300fa67c82d00000631000014017801,*,a:b0,b:b1,back:b6,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,dpup:h0.1,guide:b10,leftshoulder:b4,leftstick:b8,lefttrigger:a2,leftx:a0,lefty:a1,rightshoulder:b5,rightstick:b9,righttrigger:a5,rightx:a3,righty:a4,start:b7,x:b2,y:b3,platform:Windows,";

    private static readonly GamepadInfo Pad = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, Guid8, EightBitDoMapping);

    private LaunchContext With(string platform, AppSettings settings, GamepadInfo pad, EmulatorHost? host = null, bool restore = false) => new()
    {
        RomPath = Path.Combine(_root, "game.bin"), InstallDir = Path.Combine(_root, "emu"), ExePath = Path.Combine(_root, "emu", "emu.exe"),
        PlatformSlug = platform, BiosFiles = [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows, Gamepad = pad,
        Controls = ControllerMap.For(settings, pad, platform), Toggles = ControllerMap.Toggles(settings, pad, platform),
        ControlsCustomised = ControllerMap.Changed(settings, pad, platform) > 0, ControlsRestore = restore,
    };

    private static void Choose(AppSettings s, string platform, string slot, PadControl control) => s.SetControllerChoice(Pad.Key, Pad.Name, platform, slot, control);

    // ------------------------------------------------------------------ SDL's mapping line

    [Fact]
    public void SDL_mapping_gets_an_output_taken_from_another_input_of_the_same_pad()
    {
        string line = SdlMappingRemap.Build(EightBitDoMapping, new Dictionary<string, string> { ["a"] = "b", ["b"] = "a" })!;
        Assert.StartsWith(Guid8 + ",*,", line);
        Assert.Contains(",a:b1,", line);          // A now comes from what B was
        Assert.Contains(",b:b0,", line);
        Assert.Contains(",x:b2,", line);          // the rest untouched
        Assert.EndsWith("platform:Windows,", line);
        Assert.Null(SdlMappingRemap.Build(EightBitDoMapping, new Dictionary<string, string> { ["a"] = "a" }));   // nothing to change
        Assert.Null(SdlMappingRemap.Build("", new Dictionary<string, string> { ["a"] = "b" }));                    // no mapping for the pad
    }

    [Fact]
    public void A_stick_is_moved_whole_through_the_SDL_mapping()
    {
        string line = SdlMappingRemap.Build(EightBitDoMapping, new Dictionary<string, string> { ["leftx"] = "rightx", ["lefty"] = "righty" })!;
        Assert.Contains(",leftx:a3,", line);
        Assert.Contains(",lefty:a4,", line);
    }

    // ------------------------------------------------------------------ Xenia

    [Fact]
    public void Xenia_keeps_its_input_choice_until_a_control_is_changed_and_then_uses_SDL_with_the_pads_mapping_rewritten()
    {
        LaunchContext plain = With("xbox360", new AppSettings(), Pad);
        Assert.Null(XeniaControls.Environment(plain));
        Assert.Equal("xinput", XeniaControls.HidFor(Pad, EmulatorHost.Windows));

        AppSettings settings = new();
        Choose(settings, "xbox360", "xa", PadControl.East);   // Xbox A on the right button, B on the bottom one
        Choose(settings, "xbox360", "xb", PadControl.South);
        LaunchContext ctx = With("xbox360", settings, Pad);
        string env = XeniaControls.Environment(ctx)!["SDL_GAMECONTROLLERCONFIG"];
        Assert.Contains(",a:b1,", env);
        Assert.Contains(",b:b0,", env);
        IniFile toml = new(Path.Combine(_root, "xenia.toml"));
        XeniaControls.Apply(ctx, toml);
        Assert.Equal("\"sdl\"", toml.Get("HID", "hid"));
    }

    // ------------------------------------------------------------------ xemu


    [Fact]
    public void The_original_Xbox_controller_offers_no_axis_to_move_and_four_switches_to_invert_them()
    {
        PlatformController xbox = PlatformControllers.For("xbox");
        foreach (string? id in new[] { "lt", "rt", "ls_up", "ls_left", "rs_up", "rs_right" }) Assert.Null(xbox.Find(id));
        Assert.Equal(["invert_left_x", "invert_left_y", "invert_right_x", "invert_right_y"], xbox.Toggles.Select(t => t.Id));
        Assert.NotNull(PlatformControllers.For("xbox360").Find("lt"));   // the 360's (Xenia) still has them
        Assert.Empty(PlatformControllers.For("xbox360").Toggles);
    }

    [Fact]
    public void A_switch_is_kept_per_pad_and_platform_counts_as_a_change_and_is_cleared_with_the_rest()
    {
        AppSettings settings = new();
        Assert.Equal(0, ControllerMap.Changed(settings, Pad, "xbox"));
        settings.SetControllerToggle(Pad.Key, Pad.Name, "xbox", "invert_right_x", true);
        Assert.True(ControllerMap.ToggleOn(settings, Pad, "xbox", "invert_right_x"));
        Assert.False(ControllerMap.ToggleOn(settings, Pad, "xbox360", "invert_right_x"));
        Assert.Equal(1, ControllerMap.Changed(settings, Pad, "xbox"));
        Assert.Contains("invert_right_x", ControllerMap.Toggles(settings, Pad, "xbox"));
        settings.ClearControllerChoices(Pad.Key, "xbox");
        Assert.False(ControllerMap.ToggleOn(settings, Pad, "xbox", "invert_right_x"));
    }


    [Fact]
    public void The_PSP_has_a_controller_of_its_own()
    {
        Assert.True(PlatformControllers.HasOwn("psp"));
        Assert.Equal(PadControl.South, PlatformControllers.For("psp").Find("cross")!.Default);
    }

}
