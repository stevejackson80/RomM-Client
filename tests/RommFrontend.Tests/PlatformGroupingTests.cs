using RommFrontend.Core.Api;
using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

public class PlatformGroupingTests
{
    private static RommPlatform P(string slug, string name, string? family = null, int? generation = null) =>
        new() { Slug = slug, Name = name, FamilyName = family, Generation = generation };

    [Fact]
    public void Platforms_are_grouped_by_the_servers_family_alphabetically()
    {
        var groups = PlatformGrouping.Group([
            P("ps2", "PlayStation 2", "Sony"), P("snes", "Super Nintendo", "Nintendo"), P("genesis", "Sega Genesis", "Sega"), P("nes", "NES", "Nintendo")]);

        Assert.Equal(["Nintendo", "Sega", "Sony"], groups.Select(g => g.Manufacturer));
        Assert.Equal(["NES", "Super Nintendo"], groups[0].Platforms.Select(p => p.Name));
    }

    [Fact]
    public void Within_a_manufacturer_the_oldest_generation_comes_first_and_unknown_ones_last()
    {
        var groups = PlatformGrouping.Group([
            P("gba", "Game Boy Advance", "Nintendo", 6), P("nes", "NES", "Nintendo", 3), P("switch", "Switch", "Nintendo", 9), P("virtualboy", "Virtual Boy", "Nintendo"), P("n64", "Nintendo 64", "Nintendo", 5)]);

        Assert.Equal(["NES", "Nintendo 64", "Game Boy Advance", "Switch", "Virtual Boy"], groups.Single().Platforms.Select(p => p.Name));
    }

    [Fact]
    public void Without_a_family_the_platform_is_placed_by_what_it_is_known_to_be()
    {
        Assert.Equal("Nintendo", PlatformGrouping.Manufacturer(P("snes", "Super Nintendo")));
        Assert.Equal("Sega", PlatformGrouping.Manufacturer(P("genesis-slash-megadrive", "Sega Mega Drive")));   // an alias of a known slug
        Assert.Equal("Sony", PlatformGrouping.Manufacturer(P("psx", "PlayStation")));
        Assert.Equal(PlatformGrouping.Other, PlatformGrouping.Manufacturer(P("some-new-console", "Some New Console")));
    }

    [Fact]
    public void Unknown_makers_are_listed_last_and_names_differing_only_in_case_are_one_group()
    {
        var groups = PlatformGrouping.Group([P("x", "X"), P("psx", "PlayStation", "SONY"), P("ps2", "PlayStation 2", "Sony"), P("snes", "Super Nintendo", "Nintendo")]);

        Assert.Equal(["Nintendo", "SONY", PlatformGrouping.Other], groups.Select(g => g.Manufacturer));
        Assert.Equal(2, groups[1].Platforms.Count);
    }

    [Fact]
    public void An_empty_library_has_no_groups() => Assert.Empty(PlatformGrouping.Group([]));
}
