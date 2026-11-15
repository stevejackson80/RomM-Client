using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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

    private static readonly GamepadInfo EightBitDo = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106);

    [Fact]
    public void The_profile_is_for_the_sdl3_driver_and_names_the_exact_pad()
    {
        var text = RetroArchControls.ProfileText(EightBitDo);
        Assert.Contains("input_driver = \"sdl3\"", text);
        Assert.Contains("input_device = \"XInput Controller\"", text);
        Assert.Contains("input_vendor_id = \"11720\"", text);
        Assert.Contains("input_product_id = \"12550\"", text);
    }

    [Fact]
    public void The_layout_is_SDLs_gamepad_layout_so_the_stick_and_buttons_agree_with_the_pad()
    {
        var text = RetroArchControls.ProfileText(EightBitDo);
        Assert.Contains("input_b_btn = \"0\"", text);          // south
        Assert.Contains("input_a_btn = \"1\"", text);          // east
        Assert.Contains("input_up_btn = \"11\"", text);        // the d-pad is buttons, not a hat
        Assert.Contains("input_l_y_plus_axis = \"+1\"", text); // not inverted
        Assert.Contains("input_l2_axis = \"+4\"", text);
    }

    [Fact]
    public void Windows_writes_the_profile_for_the_connected_pad()
    {
        var ctx = Context(EmulatorHost.Windows, EightBitDo);
        RetroArchControls.Apply(ctx);
        Assert.Contains("input_vendor_id", File.ReadAllText(RetroArchControls.ProfilePath(ctx)));
    }

    [Fact]
    public void Nothing_is_written_on_Linux_or_with_no_pad()
    {
        RetroArchControls.Apply(Context(EmulatorHost.Linux, EightBitDo));
        RetroArchControls.Apply(Context(EmulatorHost.Windows, null));
        Assert.False(Directory.Exists(Path.Combine(_root, "ra")));
    }
}
