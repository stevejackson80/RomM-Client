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
        ["odyssey-2--videopac-g7000"] = "odyssey-2", ["videopac-g7000"] = "odyssey-2", ["magnavox-odyssey-2"] = "odyssey-2",
        ["watara-supervision"] = "supervision", ["watara-slash-quickshot-supervision"] = "supervision", ["quickshot-supervision"] = "supervision",
        // The other names RomM files the same systems under (its slugs, spellings included).
        ["game-boy-pocket"] = "gb", ["game-boy-light"] = "gb", ["game-boy-adavance-sp"] = "gba", ["game-boy-micro"] = "gba",
        ["nintendo-ds-lite"] = "nds", ["nintendo-dsi"] = "nds", ["nintendo-dsi-xl"] = "nds",
        ["atari-2600-plus"] = "atari2600", ["atari-lynx-mkii"] = "lynx",
        ["game-televisison"] = "nes", ["new-style-nes"] = "nes", ["ique-player"] = "n64",
        ["master-system-girl"] = "sms", ["master-system-super-compact"] = "sms", ["sega-game-box-9"] = "sms", ["sega-mark-iii"] = "sms", ["sega-master-system-ii"] = "sms",
        ["mega-pc"] = "genesis", ["sega-mega-drive-2-slash-genesis"] = "genesis", ["sega-mega-jet"] = "genesis", ["tera-drive"] = "genesis", ["sega-nomad"] = "genesis",
        ["super-nintendo-original-european-version"] = "snes", ["super-famicom-shvc-001"] = "snes", ["super-famicom-jr-model-shvc-101"] = "snes", ["new-style-super-nes-model-sns-101"] = "snes",
        ["supergrafx"] = "tg16", ["swancrystal"] = "wonderswan", ["fba"] = "arcade",
        ["commodore-64c"] = "c64", ["commmodore-128"] = "c128", ["commodore-64"] = "c64", ["commodore-128"] = "c128",
    };

    public static string Canonical(string slug) => Aliases.TryGetValue(slug, out string? c) ? c : slug.ToLowerInvariant();

    /// <summary>
    /// Canonical platform key -> the libretro cores that can play it (without extension), the one used unless the player
    /// chooses another first. Every name is a core the libretro build server publishes for Windows and Linux.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> RetroArchCoreOptions = new Dictionary<string, string[]>
    {
        // The first core of each platform is the one RomM's web player uses (so a save made in the browser and one made here use the
        // same core), where it has one; the rest are alternatives. PlayStation, PSP and DS are played by their own emulators unless chosen.
        ["nes"] = ["fceumm_libretro", "nestopia_libretro", "mesen_libretro", "quicknes_libretro"],
        ["snes"] = ["snes9x_libretro", "bsnes_libretro", "mesen-s_libretro", "snes9x2010_libretro"],
        ["n64"] = ["mupen64plus_next_libretro", "parallel_n64_libretro"],
        ["gb"] = ["gambatte_libretro", "sameboy_libretro", "mgba_libretro", "tgbdual_libretro"],
        ["gbc"] = ["gambatte_libretro", "sameboy_libretro", "mgba_libretro", "tgbdual_libretro"],
        ["gba"] = ["mgba_libretro", "gpsp_libretro", "vbam_libretro", "vba_next_libretro"],
        ["genesis"] = ["genesis_plus_gx_libretro", "picodrive_libretro", "blastem_libretro"],
        ["sms"] = ["genesis_plus_gx_libretro", "smsplus_libretro", "picodrive_libretro"],
        ["gamegear"] = ["genesis_plus_gx_libretro", "picodrive_libretro"],
        ["segacd"] = ["genesis_plus_gx_libretro", "picodrive_libretro"],
        ["sega32"] = ["picodrive_libretro"],
        // RomM's web player has no SG-1000 core. PicoDrive comes first because it plays either kind of file: it runs a .sg file as an
        // SG-1000 and a .sc file as an SC-3000 (pico/media.c, PicoLoadMedia), while Genesis Plus GX reads only .sg and starts anything
        // else as a Mega Drive (core/loadrom.c), so it is the second choice and the SC-3000 gets PicoDrive only. Neither needs a BIOS for
        // these. RomM's RetroArch sync pairs Genesis Plus GX with the SG-1000 (backend/handler/sync/retroarch/emulator_names.py), so saves
        // made here with PicoDrive are filed apart from ones that sync makes.
        ["sg1000"] = ["picodrive_libretro", "genesis_plus_gx_libretro"],
        ["sc3000"] = ["picodrive_libretro"],
        ["saturn"] = ["yabause_libretro", "mednafen_saturn_libretro", "kronos_libretro", "yabasanshiro_libretro"],
        ["dc"] = ["flycast_libretro"],
        ["atari2600"] = ["stella2014_libretro", "stella_libretro"],
        ["atari5200"] = ["a5200_libretro"],
        ["atari7800"] = ["prosystem_libretro"],
        ["lynx"] = ["handy_libretro", "mednafen_lynx_libretro"],
        ["jaguar"] = ["virtualjaguar_libretro"],
        ["tg16"] = ["mednafen_pce_libretro", "mednafen_pce_fast_libretro"],
        ["pc-fx"] = ["mednafen_pcfx_libretro"],
        ["neogeo"] = ["fbneo_libretro", "mame2003_plus_libretro"],
        ["arcade"] = ["mame2003_plus_libretro", "mame2003_libretro", "fbneo_libretro", "fbalpha2012_cps1_libretro", "fbalpha2012_cps2_libretro"],
        ["3do"] = ["opera_libretro"],
        ["philips-cd-i"] = ["same_cdi_libretro"],
        ["virtualboy"] = ["mednafen_vb_libretro"],
        ["ngp"] = ["mednafen_ngp_libretro", "race_libretro"],
        ["wonderswan"] = ["mednafen_wswan_libretro"],
        ["colecovision"] = ["gearcoleco_libretro", "bluemsx_libretro"],
        ["intellivision"] = ["freeintv_libretro"],
        ["vectrex"] = ["vecx_libretro"],
        ["pokemini"] = ["pokemini_libretro"],
        ["odyssey-2"] = ["o2em_libretro"],
        ["supervision"] = ["potator_libretro"],
        ["acpc"] = ["cap32_libretro", "crocods_libretro"],
        ["amiga"] = ["puae_libretro"],
        ["amiga-cd32"] = ["puae_libretro"],
        ["c64"] = ["vice_x64sc_libretro", "vice_x64_libretro"],
        ["c128"] = ["vice_x128_libretro"],
        ["c-plus-4"] = ["vice_xplus4_libretro"],
        ["cpet"] = ["vice_xpet_libretro"],
        ["vic-20"] = ["vice_xvic_libretro"],
        ["zxs"] = ["fuse_libretro"],
        ["dos"] = ["dosbox_pure_libretro"],
        // The Magnavox Odyssey has no core of its own: Odyemu, a DOS program, runs in DOSBox Pure (see OdysseyGame).
        ["odyssey"] = ["dosbox_pure_libretro"],
        ["doom"] = ["prboom_libretro"],
        // Alternatives to the standalone emulators, and what RomM's web player uses for these.
        ["psx"] = ["pcsx_rearmed_libretro", "mednafen_psx_hw_libretro"],
        ["psp"] = ["ppsspp_libretro"],
        ["nds"] = ["melonds_libretro", "desmume_libretro", "desmume2015_libretro"],
    };

    /// <summary>Canonical platform key -> the core used unless another is chosen (the first of <see cref="RetroArchCoreOptions"/>).</summary>
    public static readonly IReadOnlyDictionary<string, string> RetroArchCores =
        RetroArchCoreOptions.ToDictionary(kv => kv.Key, kv => kv.Value[0]);

    /// <summary>The core a platform uses unless another is chosen, or null when RetroArch doesn't play it.</summary>
    public static string? DefaultCore(string platformSlug) => RetroArchCores.TryGetValue(Canonical(platformSlug), out string? c) ? c : null;

    /// <summary>
    /// Platforms whose default core was changed to the one RomM's web player uses, and the core that was the default before. That core
    /// keeps the save folders and the server name ("retroarch") the platform's usual core always had, so nothing already saved moves; the
    /// new default has folders and a server name of its own, like any other core.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> FormerDefaults = new Dictionary<string, string>
    {
        ["nes"] = "mesen_libretro", ["atari2600"] = "stella_libretro", ["colecovision"] = "bluemsx_libretro",
        ["saturn"] = "mednafen_saturn_libretro", ["tg16"] = "mednafen_pce_fast_libretro", ["arcade"] = "fbneo_libretro",
    };

    /// <summary>
    /// The core whose saves and resume points live in the platform's original (unnamed) folders and under the plain "retroarch" name on
    /// the server: the former default where it was changed, otherwise the default. Null when RetroArch doesn't play the platform.
    /// </summary>
    public static string? LegacyCore(string platformSlug) => FormerDefaults.TryGetValue(Canonical(platformSlug), out string? c) ? c : DefaultCore(platformSlug);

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
        ["bluemsx_libretro"] = "blueMSX", ["freeintv_libretro"] = "FreeIntv", ["vecx_libretro"] = "VecX", ["pokemini_libretro"] = "PokeMini", ["o2em_libretro"] = "O2EM", ["potator_libretro"] = "Potator",
        ["gearcoleco_libretro"] = "GearColeco", ["mame2003_libretro"] = "MAME 2003", ["smsplus_libretro"] = "SMS Plus GX",
        ["fbalpha2012_cps1_libretro"] = "FBAlpha 2012 CPS-1", ["fbalpha2012_cps2_libretro"] = "FBAlpha 2012 CPS-2",
        ["a5200_libretro"] = "a5200", ["mednafen_pcfx_libretro"] = "Beetle PC-FX", ["same_cdi_libretro"] = "SAME_CDi",
        ["cap32_libretro"] = "Caprice32", ["crocods_libretro"] = "CrocoDS", ["puae_libretro"] = "PUAE",
        ["vice_x64sc_libretro"] = "VICE x64sc", ["vice_x64_libretro"] = "VICE x64 (fast)", ["vice_x128_libretro"] = "VICE x128",
        ["vice_xplus4_libretro"] = "VICE xplus4", ["vice_xpet_libretro"] = "VICE xpet", ["vice_xvic_libretro"] = "VICE xvic",
        ["fuse_libretro"] = "Fuse", ["dosbox_pure_libretro"] = "DOSBox Pure", ["prboom_libretro"] = "PrBoom",
        ["pcsx_rearmed_libretro"] = "PCSX ReARMed", ["mednafen_psx_hw_libretro"] = "Beetle PSX HW", ["ppsspp_libretro"] = "PPSSPP",
        ["melonds_libretro"] = "melonDS", ["desmume_libretro"] = "DeSmuME", ["desmume2015_libretro"] = "DeSmuME 2015",
    };

    /// <summary>
    /// Game files a core is offered for but can't open. Genesis Plus GX picks the system from the extension and starts a .sc (SC-3000)
    /// file as a Mega Drive (core/loadrom.c), so an SG-1000 game kept as .sc must be played with PicoDrive.
    /// </summary>
    private static readonly Dictionary<string, string[]> UnreadableExtensions = new()
    {
        ["genesis_plus_gx_libretro"] = [".sc"],
    };

    /// <summary>Whether a core can't open this game file, although it plays the file's platform.</summary>
    public static bool CannotOpen(string? core, string fileName) =>
        core is not null && UnreadableExtensions.TryGetValue(core, out string[]? extensions)
                         && extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    /// <summary>The first of a platform's RetroArch cores that can open this game file, or null when none of them can.</summary>
    public static string? CoreThatCanOpen(string platformSlug, string fileName) =>
        RetroArchCoreOptions.TryGetValue(Canonical(platformSlug), out string[]? cores) ? cores.FirstOrDefault(c => !CannotOpen(c, fileName)) : null;

    /// <summary>What a core is called to the player ("Genesis Plus GX"); an unknown core is shown by its file name.</summary>
    public static string CoreLabel(string core) => CoreNames.TryGetValue(core, out string? n) ? n : core.Replace("_libretro", "");
}
