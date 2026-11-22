using RommFrontend.Core.Api;

namespace RommFrontend.Tests;

/// <summary>Tests for asset URL.</summary>
public sealed class AssetUrlTests
{
    [Theory]
    [InlineData("/assets/romm/resources/roms/1/2/cover/small.png?ts=2026-11-10 01:33:42", "http://h/assets/romm/resources/roms/1/2/cover/small.png?ts=2026-11-10%2001:33:42")]
    [InlineData("roms/1/2/cover/small.png", "http://h/assets/romm/resources/roms/1/2/cover/small.png")]
    [InlineData("https://cdn/x.png", "https://cdn/x.png")]
    public void ResolveAsset_handles_full_relative_and_absolute(string input, string expected)
    {
        using (RommApiClient c = new("http://h", null, "t", true))
        {
            Assert.Equal(expected, c.ResolveAsset(input));
        }
    }
}
