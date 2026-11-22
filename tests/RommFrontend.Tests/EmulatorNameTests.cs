using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator name.</summary>
public sealed class EmulatorNameTests
{
    [Theory]
    [InlineData("rpcs3", "RPCS3")]
    [InlineData("azahar", "Azahar")]
    [InlineData("cemu", "Cemu")]
    [InlineData("xemu", "xemu")]
    [InlineData("xenia", "Xenia Canary")]
    [InlineData("dolphin", "Dolphin")]
    [InlineData("retroarch", "RetroArch")]
    public void The_short_name_drops_the_platform_in_brackets(string id, string expected) =>
        Assert.Equal(expected, EmulatorCatalog.ById(id)!.ShortName);

    [Fact]
    public void No_emulator_short_name_has_brackets_and_the_full_names_are_unchanged()
    {
        Assert.All(EmulatorCatalog.All, e => Assert.DoesNotContain("(", e.ShortName));
        Assert.Equal("RPCS3 (PS3)", EmulatorCatalog.ById("rpcs3")!.Name);   // install dialogs still say the full name
    }
}
