using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

/// <summary>Tests for platform style.</summary>
public sealed class PlatformStyleTests
{
    [Theory]
    [InlineData("nes", "#E5484D")]
    [InlineData("gba", "#6A5ACD")]
    [InlineData("genesis-slash-megadrive", "#3B82F6")] // alias resolves to genesis
    [InlineData("GBA", "#6A5ACD")]                      // case-insensitive
    public void Known_platforms_have_their_signature_colour(string slug, string expected) =>
        Assert.Equal(expected, PlatformStyle.AccentHex(slug));

    [Fact]
    public void Unknown_platform_falls_back_to_the_manufacturer_colour() =>
        Assert.Equal("#E5484D", PlatformStyle.AccentHex("some-new-nintendo-thing", "Nintendo"));

    [Theory]
    [InlineData("zx-spectrum")]
    [InlineData("amiga")]
    [InlineData("")]
    public void Unknown_platform_gets_a_valid_stable_colour(string slug)
    {
        string a = PlatformStyle.AccentHex(slug);
        Assert.Matches("^#[0-9A-F]{6}$", a);
        Assert.Equal(a, PlatformStyle.AccentHex(slug));
    }

    [Fact]
    public void Different_unknown_platforms_get_different_colours() =>
        Assert.NotEqual(PlatformStyle.AccentHex("amiga"), PlatformStyle.AccentHex("zx-spectrum"));
}
