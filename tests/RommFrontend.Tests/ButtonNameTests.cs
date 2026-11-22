namespace RommFrontend.Tests;

/// <summary>Tests for button name.</summary>
public sealed class ButtonNameTests
{
    [Theory]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Confirm, "A")]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Menu, "Menu")]
    [InlineData(RommFrontend.Core.Input.InputSource.Xbox, RommFrontend.Core.Input.Glyph.Move, "D-pad")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Confirm, "Cross")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Back, "Circle")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.Menu, "Options")]
    [InlineData(RommFrontend.Core.Input.InputSource.PlayStation, RommFrontend.Core.Input.Glyph.PageLeft, "L1")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, RommFrontend.Core.Input.Glyph.Confirm, "Enter")]
    [InlineData(RommFrontend.Core.Input.InputSource.KeyboardMouse, RommFrontend.Core.Input.Glyph.Move, "Arrow keys")]
    public void Names_read_naturally_in_sentences(RommFrontend.Core.Input.InputSource d, RommFrontend.Core.Input.Glyph g, string expected) =>
        Assert.Equal(expected, RommFrontend.Core.Input.ButtonLabels.Name(d, g));
}
