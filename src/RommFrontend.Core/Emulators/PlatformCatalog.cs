namespace RommFrontend.Core.Emulators;

/// <summary>Maps RomM platform slugs (IGDB-style, with variants) to canonical keys and libretro cores.</summary>
public static class PlatformCatalog
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["famicom"] = "nes", ["fds"] = "nes", ["nintendo-entertainment-system"] = "nes",
        ["sfam"] = "snes", ["super-famicom"] = "snes", ["super-nintendo"] = "snes",
        ["nintendo-64"] = "n64",
        ["game-boy"] = "gb", ["game-boy-color"] = "gbc", ["game-boy-advance"] = "gba",
        ["nintendo-ds"] = "nds", ["ds"] = "nds", ["nintendo-3ds"] = "3ds", ["new-nintendo-3ds"] = "3ds",
        ["gamecube"] = "ngc", ["nintendo-gamecube"] = "ngc", ["gc"] = "ngc",
        ["nintendo-wii"] = "wii", ["wiiu"] = "wiiu", ["wii-u"] = "wiiu",
        ["ps"] = "psx", ["ps1"] = "psx", ["playstation"] = "psx",
        ["playstation-2"] = "ps2", ["playstation-3"] = "ps3",
        ["playstation-portable"] = "psp",
        ["megadrive"] = "genesis", ["mega-drive"] = "genesis", ["genesis-slash-megadrive"] = "genesis", ["sega-genesis"] = "genesis",
        ["sega-master-system"] = "sms", ["mastersystem"] = "sms",
        ["sega-game-gear"] = "gamegear",
        ["sega-cd"] = "segacd", ["sega-saturn"] = "saturn", ["sega-32x"] = "sega32", ["32x"] = "sega32",
        ["dreamcast"] = "dc", ["sega-dreamcast"] = "dc",
        ["atari-2600"] = "atari2600", ["atari-7800"] = "atari7800", ["atari-lynx"] = "lynx", ["atari-jaguar"] = "jaguar",
        ["pc-engine"] = "tg16", ["turbografx16--1"] = "tg16", ["turbografx-16-slash-pc-engine"] = "tg16", ["pcengine"] = "tg16",
        ["turbografx-cd"] = "tg16", ["pc-engine-cd"] = "tg16", ["pcenginecd"] = "tg16",
        ["neo-geo"] = "neogeo", ["neogeoaes"] = "neogeo", ["neogeomvs"] = "neogeo", ["neo-geo-aes"] = "neogeo", ["neo-geo-mvs"] = "neogeo",
        ["mame"] = "arcade", ["fbneo"] = "arcade", ["cps1"] = "arcade", ["cps2"] = "arcade", ["cps3"] = "arcade",
        ["neo-geo-pocket"] = "ngp", ["neo-geo-pocket-color"] = "ngp", ["ngpc"] = "ngp",
        ["wonderswan-color"] = "wonderswan", ["wsc"] = "wonderswan", ["ws"] = "wonderswan",
        ["virtual-boy"] = "virtualboy", ["3do-interactive-multiplayer"] = "3do",
        ["xbox-360"] = "xbox360", ["microsoft-xbox-360"] = "xbox360",
        ["microsoft-xbox"] = "xbox", ["original-xbox"] = "xbox",
        ["colecovision"] = "colecovision", ["pokemon-mini"] = "pokemini",
    };

    public static string Canonical(string slug) => Aliases.TryGetValue(slug, out var c) ? c : slug.ToLowerInvariant();

    /// <summary>Canonical platform key -> libretro core (without extension).</summary>
    public static readonly IReadOnlyDictionary<string, string> RetroArchCores = new Dictionary<string, string>
    {
        ["nes"] = "mesen_libretro",
        ["snes"] = "snes9x_libretro",
        ["n64"] = "mupen64plus_next_libretro",
        ["gb"] = "gambatte_libretro",
        ["gbc"] = "gambatte_libretro",
        ["gba"] = "mgba_libretro",
        ["genesis"] = "genesis_plus_gx_libretro",
        ["sms"] = "genesis_plus_gx_libretro",
        ["gamegear"] = "genesis_plus_gx_libretro",
        ["segacd"] = "genesis_plus_gx_libretro",
        ["sega32"] = "picodrive_libretro",
        ["saturn"] = "mednafen_saturn_libretro",
        ["dc"] = "flycast_libretro",
        ["atari2600"] = "stella_libretro",
        ["atari7800"] = "prosystem_libretro",
        ["lynx"] = "handy_libretro",
        ["jaguar"] = "virtualjaguar_libretro",
        ["tg16"] = "mednafen_pce_fast_libretro",
        ["neogeo"] = "fbneo_libretro",
        ["arcade"] = "fbneo_libretro",
        ["3do"] = "opera_libretro",
        ["virtualboy"] = "mednafen_vb_libretro",
        ["ngp"] = "mednafen_ngp_libretro",
        ["wonderswan"] = "mednafen_wswan_libretro",
        ["colecovision"] = "bluemsx_libretro",
        ["intellivision"] = "freeintv_libretro",
        ["vectrex"] = "vecx_libretro",
        ["pokemini"] = "pokemini_libretro",
    };
}
