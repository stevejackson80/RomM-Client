using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for RetroArch firmware.</summary>
public sealed class RetroArchFirmwareTests
{
    private static string[] Files(params string[] names) => names.Select(n => Path.Combine("cache", "bios", "x", n)).ToArray();

    [Fact]
    public void A_3do_game_needs_one_of_operas_bioses_and_the_message_names_the_platform_and_what_to_add()
    {
        string? problem = RetroArchFirmware.Problem("3do", "opera_libretro", "3DO Interactive Multiplayer", []);
        Assert.NotNull(problem);
        Assert.Contains("3DO Interactive Multiplayer games need a 3DO BIOS (for example panafz10.bin)", problem);
        Assert.Contains("Add it as firmware on the platform in RomM", problem);

        Assert.Null(RetroArchFirmware.Problem("3do", "opera_libretro", "3DO", Files("panafz10.bin")));
        Assert.Null(RetroArchFirmware.Problem("3do", "opera_libretro", "3DO", Files("GOLDSTAR.BIN")));   // any one will do, whatever the case
        Assert.NotNull(RetroArchFirmware.Problem("3do", "opera_libretro", "3DO", Files("something-else.bin")));
    }

    [Fact]
    public void Every_group_must_be_met_and_a_group_is_met_by_any_of_its_files()
    {
        Assert.NotNull(RetroArchFirmware.Problem("intellivision", "freeintv_libretro", "Intellivision", Files("exec.bin")));
        Assert.NotNull(RetroArchFirmware.Problem("intellivision", "freeintv_libretro", "Intellivision", Files("grom.bin")));
        Assert.Null(RetroArchFirmware.Problem("intellivision", "freeintv_libretro", "Intellivision", Files("exec.bin", "grom.bin")));
        Assert.Null(RetroArchFirmware.Problem("segacd", "picodrive_libretro", "Sega CD", Files("bios_CD_E.bin")));
        Assert.NotNull(RetroArchFirmware.Problem("segacd", "genesis_plus_gx_libretro", "Sega CD", Files("bios_MD.bin")));
    }

    [Fact]
    public void A_platform_alias_and_the_cores_it_is_limited_to_are_respected()
    {
        Assert.NotNull(RetroArchFirmware.Problem("philips-cd-i", "same_cdi_libretro", "CD-i", []));
        Assert.NotNull(RetroArchFirmware.Problem("sega-cd", "picodrive_libretro", "Sega CD", []));      // RomM's other name for it
        Assert.Null(RetroArchFirmware.Problem("colecovision", "bluemsx_libretro", "ColecoVision", []));   // that core does not use this file
        Assert.NotNull(RetroArchFirmware.Problem("colecovision", "gearcoleco_libretro", "ColecoVision", []));
        Assert.NotNull(RetroArchFirmware.Problem("videopac-g7000", "o2em_libretro", "Odyssey 2", []));           // another name for the Odyssey 2
        Assert.Null(RetroArchFirmware.Problem("odyssey-2", "o2em_libretro", "Odyssey 2", Files("o2rom.bin")));
    }

    [Theory]
    [InlineData("nes")]
    [InlineData("lynx")]
    [InlineData("dc")]
    [InlineData("saturn")]
    [InlineData("amiga")]
    [InlineData("atari5200")]
    [InlineData("neogeo")]
    [InlineData("tg16")]
    [InlineData("arcade")]
    public void Nothing_is_demanded_where_the_core_has_a_replacement_or_the_game_decides(string platform)
    {
        Assert.Null(RetroArchFirmware.Problem(platform, PlatformCatalog.DefaultCore(platform), "x", []));
    }

    [Fact]
    public void Every_rule_is_for_a_platform_and_cores_that_exist()
    {
        foreach (RetroArchFirmware.Rule rule in RetroArchFirmware.Rules)
        {
            Assert.True(PlatformCatalog.RetroArchCoreOptions.TryGetValue(rule.Platform, out string[]? cores), $"{rule.Platform} is not a RetroArch platform");
            foreach (string core in rule.Cores) Assert.Contains(core, cores!);
        }
    }
}
