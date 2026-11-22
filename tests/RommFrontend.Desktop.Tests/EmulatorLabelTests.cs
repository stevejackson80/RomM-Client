using RommFrontend.Core.Emulators;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for emulator label.</summary>
public sealed class EmulatorLabelTests
{
    [Fact]
    public void Only_RetroArch_names_its_core_and_no_label_repeats_the_platform()
    {
        EmulatorRequirement retroArch = new(EmulatorCatalog.ById("retroarch")!, "genesis-slash-megadrive", "genesis_plus_gx_libretro", true);
        Assert.Equal("RetroArch · Genesis Plus GX", PlayService.EmulatorLabel(retroArch));

        EmulatorRequirement rpcs3 = new(EmulatorCatalog.ById("rpcs3")!, "ps3", null, true);
        Assert.Equal("RPCS3", PlayService.EmulatorLabel(rpcs3));   // not "RPCS3 (PS3)": the platform is said beside it

        Assert.Equal("Xenia Canary", PlayService.EmulatorLabel(new EmulatorRequirement(EmulatorCatalog.ById("xenia")!, "xbox360", null, true)));
        Assert.Equal("Dolphin", PlayService.EmulatorLabel(new EmulatorRequirement(EmulatorCatalog.ById("dolphin")!, "wii", null, true)));
    }
}
