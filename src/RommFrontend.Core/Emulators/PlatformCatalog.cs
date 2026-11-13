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

    /// <summary>
    /// Canonical platform key -> the libretro cores that can play it (without extension), the one used unless the player
    /// chooses another first. Every name is a core the libretro build server publishes for Windows and Linux.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> RetroArchCoreOptions = new Dictionary<string, string[]>
    {
        ["nes"] = ["mesen_libretro", "nestopia_libretro", "fceumm_libretro", "quicknes_libretro"],
        ["snes"] = ["snes9x_libretro", "bsnes_libretro", "mesen-s_libretro", "snes9x2010_libretro"],
        ["n64"] = ["mupen64plus_next_libretro", "parallel_n64_libretro"],
        ["gb"] = ["gambatte_libretro", "sameboy_libretro", "mgba_libretro", "tgbdual_libretro"],
        ["gbc"] = ["gambatte_libretro", "sameboy_libretro", "mgba_libretro", "tgbdual_libretro"],
        ["gba"] = ["mgba_libretro", "gpsp_libretro", "vbam_libretro", "vba_next_libretro"],
        ["genesis"] = ["genesis_plus_gx_libretro", "picodrive_libretro", "blastem_libretro"],
        ["sms"] = ["genesis_plus_gx_libretro", "picodrive_libretro"],
        ["gamegear"] = ["genesis_plus_gx_libretro", "picodrive_libretro"],
        ["segacd"] = ["genesis_plus_gx_libretro", "picodrive_libretro"],
        ["sega32"] = ["picodrive_libretro"],
        ["saturn"] = ["mednafen_saturn_libretro", "yabause_libretro", "kronos_libretro", "yabasanshiro_libretro"],
        ["dc"] = ["flycast_libretro"],
        ["atari2600"] = ["stella_libretro", "stella2014_libretro"],
        ["atari7800"] = ["prosystem_libretro"],
        ["lynx"] = ["handy_libretro", "mednafen_lynx_libretro"],
        ["jaguar"] = ["virtualjaguar_libretro"],
        ["tg16"] = ["mednafen_pce_fast_libretro", "mednafen_pce_libretro"],
        ["neogeo"] = ["fbneo_libretro", "mame2003_plus_libretro"],
        ["arcade"] = ["fbneo_libretro", "mame2003_plus_libretro"],
        ["3do"] = ["opera_libretro"],
        ["virtualboy"] = ["mednafen_vb_libretro"],
        ["ngp"] = ["mednafen_ngp_libretro", "race_libretro"],
        ["wonderswan"] = ["mednafen_wswan_libretro"],
        ["colecovision"] = ["bluemsx_libretro"],
        ["intellivision"] = ["freeintv_libretro"],
        ["vectrex"] = ["vecx_libretro"],
        ["pokemini"] = ["pokemini_libretro"],
    };

    /// <summary>Canonical platform key -> the core used unless another is chosen (the first of <see cref="RetroArchCoreOptions"/>).</summary>
    public static readonly IReadOnlyDictionary<string, string> RetroArchCores =
        RetroArchCoreOptions.ToDictionary(kv => kv.Key, kv => kv.Value[0]);

    /// <summary>The core a platform uses unless another is chosen, or null when RetroArch doesn't play it.</summary>
    public static string? DefaultCore(string platformSlug) => RetroArchCores.TryGetValue(Canonical(platformSlug), out var c) ? c : null;

    private static readonly Dictionary<string, string> CoreNames = new()
    {
        ["mesen_libretro"] = "Mesen", ["nestopia_libretro"] = "Nestopia UE", ["fceumm_libretro"] = "FCEUmm", ["quicknes_libretro"] = "QuickNES",
        ["snes9x_libretro"] = "Snes9x", ["bsnes_libretro"] = "bsnes", ["mesen-s_libretro"] = "Mesen-S", ["snes9x2010_libretro"] = "Snes9x 2010",
        ["mupen64plus_next_libretro"] = "Mupen64Plus-Next", ["parallel_n64_libretro"] = "ParaLLEl N64",
        ["gambatte_libretro"] = "Gambatte", ["sameboy_libretro"] = "SameBoy", ["mgba_libretro"] = "mGBA", ["tgbdual_libretro"] = "TGB Dual",
        ["gpsp_libretro"] = "gpSP", ["vbam_libretro"] = "VBA-M", ["vba_next_libretro"] = "VBA Next",
        ["genesis_plus_gx_libretro"] = "Genesis Plus GX", ["picodrive_libretro"] = "PicoDrive", ["blastem_libretro"] = "BlastEm",
        ["mednafen_saturn_libretro"] = "Beetle Saturn", ["yabause_libretro"] = "Yabause", ["kronos_libretro"] = "Kronos", ["yabasanshiro_libretro"] = "YabaSanshiro",
        ["flycast_libretro"] = "Flycast", ["stella_libretro"] = "Stella", ["stella2014_libretro"] = "Stella 2014", ["prosystem_libretro"] = "ProSystem",
        ["handy_libretro"] = "Handy", ["mednafen_lynx_libretro"] = "Beetle Lynx", ["virtualjaguar_libretro"] = "Virtual Jaguar",
        ["mednafen_pce_fast_libretro"] = "Beetle PCE Fast", ["mednafen_pce_libretro"] = "Beetle PCE",
        ["fbneo_libretro"] = "FinalBurn Neo", ["mame2003_plus_libretro"] = "MAME 2003-Plus", ["opera_libretro"] = "Opera",
        ["mednafen_vb_libretro"] = "Beetle VB", ["mednafen_ngp_libretro"] = "Beetle NeoPop", ["race_libretro"] = "RACE", ["mednafen_wswan_libretro"] = "Beetle WonderSwan",
        ["bluemsx_libretro"] = "blueMSX", ["freeintv_libretro"] = "FreeIntv", ["vecx_libretro"] = "VecX", ["pokemini_libretro"] = "PokeMini",
    };

    /// <summary>What a core is called to the player ("Genesis Plus GX"); an unknown core is shown by its file name.</summary>
    public static string CoreLabel(string core) => CoreNames.TryGetValue(core, out var n) ? n : core.Replace("_libretro", "");
}
