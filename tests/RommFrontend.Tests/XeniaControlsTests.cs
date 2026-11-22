using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for Xenia controls.</summary>
public sealed class XeniaControlsTests
{
    private static GamepadInfo Pad(GamepadFamily family) => new("Test pad", family);

    [Fact]
    public void An_Xbox_style_pad_on_Windows_is_read_through_XInput()
        => Assert.Equal("xinput", XeniaControls.HidFor(Pad(GamepadFamily.Xbox), EmulatorHost.Windows));

    [Theory]
    [InlineData(GamepadFamily.PlayStation)]
    [InlineData(GamepadFamily.Other)]
    public void Other_pads_are_read_through_SDL(GamepadFamily family)
        => Assert.Equal("sdl", XeniaControls.HidFor(Pad(family), EmulatorHost.Windows));

    [Fact]
    public void On_Linux_everything_is_read_through_SDL()
        => Assert.Equal("sdl", XeniaControls.HidFor(Pad(GamepadFamily.Xbox), EmulatorHost.Linux));

    [Fact]
    public void With_no_controller_the_setting_is_left_alone()
        => Assert.Null(XeniaControls.HidFor(null, EmulatorHost.Windows));
}
