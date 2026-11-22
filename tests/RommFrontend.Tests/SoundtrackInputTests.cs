using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for soundtrack input.</summary>
public sealed class SoundtrackInputTests
{
    [Fact]
    public void R2_on_a_playstation_pad_toggles_the_soundtrack()
    {
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(1u << 7, 0xFFFF, 32767, 32767, set);
        Assert.Equal([RommFrontend.Core.Input.InputAction.Soundtrack], set);
    }

    [Theory]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, "RT")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, "R2")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, "F6")]
    public void Soundtrack_button_has_a_name_per_device(RommFrontend.Core.Input.InputSource d, string expected) =>
        Assert.Equal(expected, RommFrontend.Core.Input.ButtonLabels.Name(d, RommFrontend.Core.Input.Glyph.Soundtrack));
}
