using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for RetroArch controls.</summary>
public sealed class RetroArchControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-ra-" + Guid.NewGuid().ToString("N"));

    public RetroArchControlsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(EmulatorHost host, GamepadInfo? pad) => new()
    {
        RomPath = Path.Combine(_root, "game.md"), InstallDir = Path.Combine(_root, "ra"), ExePath = Path.Combine(_root, "ra", "retroarch.exe"),
        PlatformSlug = "genesis", BiosFiles = [], Paths = new AppPaths(_root), Host = host, Gamepad = pad,
    };

    private static readonly GamepadInfo EightBitDo = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, JoystickIndex: 1);

    [Fact]
    public void The_profile_is_for_the_sdl2_driver_and_names_the_exact_pad()
    {
        string text = RetroArchControls.ProfileText(EightBitDo);
        Assert.Contains("input_driver = \"sdl2\"", text);
        Assert.Contains("input_device = \"XInput Controller\"", text);
        Assert.Contains("input_vendor_id = \"11720\"", text);
        Assert.Contains("input_product_id = \"12550\"", text);
    }

    [Fact]
    public void The_layout_is_SDLs_gamepad_layout_so_the_stick_and_buttons_agree_with_the_pad()
    {
        string text = RetroArchControls.ProfileText(EightBitDo);
        Assert.Contains("input_b_btn = \"0\"", text);          // south
        Assert.Contains("input_a_btn = \"1\"", text);          // east
        Assert.Contains("input_up_btn = \"11\"", text);        // the d-pad is buttons, not a hat
        Assert.Contains("input_l_y_plus_axis = \"+1\"", text); // not inverted
        Assert.Contains("input_l2_axis = \"+4\"", text);
    }

    [Fact]
    public void Windows_writes_player_ones_buttons_into_the_config_whatever_the_core()
    {
        LaunchContext ctx = Context(EmulatorHost.Windows, EightBitDo);
        string path = Path.Combine(_root, "retroarch.cfg");
        FlatCfg cfg = new(path);
        RetroArchControls.Apply(ctx, cfg);
        cfg.Save();
        string text = File.ReadAllText(path);
        Assert.Contains("input_joypad_driver = \"sdl2\"", text);
        Assert.Contains("input_autodetect_enable = \"false\"", text);
        Assert.Contains("input_player1_b_btn = \"0\"", text);
        Assert.Contains("input_player1_l2_axis = \"+4\"", text);
        Assert.Contains("input_menu_toggle_btn = \"5\"", text);
        Assert.Contains("input_player1_joypad_index = \"1\"", text);   // not the first joystick (vJoy, another pad)
    }

    [Fact]
    public void Nothing_is_written_on_Linux_and_autodetect_stays_on_with_no_pad()
    {
        string path = Path.Combine(_root, "retroarch.cfg");
        FlatCfg linux = new(path);
        RetroArchControls.Apply(Context(EmulatorHost.Linux, EightBitDo), linux);
        linux.Save();
        Assert.False(File.Exists(path) && File.ReadAllText(path).Contains("input_player1"));

        FlatCfg none = new(path);
        RetroArchControls.Apply(Context(EmulatorHost.Windows, null), none);
        none.Save();
        string text = File.ReadAllText(path);
        Assert.Contains("input_autodetect_enable = \"true\"", text);
        Assert.DoesNotContain("input_player1", text);
    }
}
