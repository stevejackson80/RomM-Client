using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;

namespace RommFrontend.Tests;

/// <summary>Tests for pad glyph.</summary>
public sealed class PadGlyphTests
{
    [Fact]
    public void The_right_button_is_B_on_Xbox_A_on_Nintendo_and_Circle_on_PlayStation()
    {
        Assert.Equal("B", PadGlyphs.Name(InputSource.Xbox, PadControl.East));
        Assert.Equal("A", PadGlyphs.Name(InputSource.Nintendo, PadControl.East));
        Assert.Equal("Circle", PadGlyphs.Name(InputSource.PlayStation, PadControl.East));
        Assert.Equal("NA", PadGlyphs.FaceToken(InputSource.Nintendo, PadControl.East));
        Assert.Equal("Circle", PadGlyphs.FaceToken(InputSource.PlayStation, PadControl.East));
    }

    [Fact]
    public void The_other_face_buttons_and_the_triggers_follow_each_style()
    {
        Assert.Equal("B", PadGlyphs.Name(InputSource.Nintendo, PadControl.South));
        Assert.Equal("Y", PadGlyphs.Name(InputSource.Nintendo, PadControl.West));
        Assert.Equal("X", PadGlyphs.Name(InputSource.Nintendo, PadControl.North));
        Assert.Equal("ZL", PadGlyphs.Name(InputSource.Nintendo, PadControl.LeftTrigger));
        Assert.Equal("R1", PadGlyphs.Name(InputSource.PlayStation, PadControl.RightShoulder));
        Assert.Equal("+", PadGlyphs.Caption(InputSource.Nintendo, PadControl.Start));
        Assert.Null(PadGlyphs.FaceToken(InputSource.Xbox, PadControl.Start));
    }

    [Fact]
    public void The_hint_bars_names_for_a_Nintendo_pad_follow_the_bottom_button_being_confirm()
    {
        Assert.Equal("NB", ButtonLabels.Token(InputSource.Nintendo, Glyph.Confirm));
        Assert.Equal("NA", ButtonLabels.Token(InputSource.Nintendo, Glyph.Back));
        Assert.Equal("Plus", ButtonLabels.Token(InputSource.Nintendo, Glyph.Menu));
    }

    [Fact]
    public void A_pad_is_drawn_in_the_style_it_is_labelled_in()
    {
        Assert.Equal(InputSource.Nintendo, new GamepadInfo("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106).Glyphs);               // 8BitDo
        Assert.Equal(InputSource.Nintendo, new GamepadInfo("Pro Controller", GamepadFamily.Other, 0x057E, 0x2009).Glyphs);
        Assert.Equal(InputSource.Nintendo, new GamepadInfo("Something", GamepadFamily.Other, NintendoType: true).Glyphs);
        Assert.Equal(InputSource.PlayStation, new GamepadInfo("PS4 Controller", GamepadFamily.PlayStation, 0x054C, 0x05C4).Glyphs);
        Assert.Equal(InputSource.Xbox, new GamepadInfo("Xbox Controller", GamepadFamily.Xbox, 0x045E, 0x0B12).Glyphs);
        Assert.Equal(InputSource.Xbox, new GamepadInfo("Generic", GamepadFamily.Other).Glyphs);
    }
}
