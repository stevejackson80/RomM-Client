using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for button label.</summary>
public sealed class ButtonLabelTests
{
    private static string T(RommFrontend.Core.Input.InputSource d, RommFrontend.Core.Input.Glyph g) =>
        RommFrontend.Core.Input.ButtonLabels.Token(d, g);

    [Theory]
    [InlineData(RommFrontend.Core.Input.Glyph.Confirm, "A", "Cross", "Enter")]
    [InlineData(RommFrontend.Core.Input.Glyph.Back, "B", "Circle", "Esc")]
    [InlineData(RommFrontend.Core.Input.Glyph.Search, "X", "Square", "F3")]
    [InlineData(RommFrontend.Core.Input.Glyph.Options, "Y", "Triangle", "F4")]
    [InlineData(RommFrontend.Core.Input.Glyph.PageLeft, "LB", "L1", "PgUp")]
    [InlineData(RommFrontend.Core.Input.Glyph.PageRight, "RB", "R1", "PgDn")]
    [InlineData(RommFrontend.Core.Input.Glyph.Menu, "Menu", "Options", "F10")]
    public void Each_glyph_has_a_name_per_device(RommFrontend.Core.Input.Glyph g, string xbox, string ps, string kb)
    {
        Assert.Equal(xbox, T(RommFrontend.Core.Input.InputSource.Xbox, g));
        Assert.Equal(ps, T(RommFrontend.Core.Input.InputSource.PlayStation, g));
        Assert.Equal(kb, T(RommFrontend.Core.Input.InputSource.KeyboardMouse, g));
    }

    [Fact]
    public void Playstation_names_match_the_sony_pad_bindings()
    {
        // SonyPadMapper: Cross(1)=Accept, Circle(2)=Back, Square(0)=Search, Triangle(3)=Options.
        HashSet<InputAction> set = new();
        RommFrontend.Core.Input.SonyPadMapper.Map(1u << 1, 0xFFFF, 32767, 32767, set);
        Assert.Equal([RommFrontend.Core.Input.InputAction.Accept], set);
        Assert.Equal("Cross", T(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Confirm));
    }
}
