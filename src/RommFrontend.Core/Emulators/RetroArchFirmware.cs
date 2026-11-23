namespace RommFrontend.Core.Emulators;

/// <summary>
/// The firmware a RetroArch core cannot start a game without. A core with none of it stays open on a blank screen (Opera) or closes with
/// an error nobody sees, so the app checks before the game is downloaded and says what to add to the RomM server. Only firmware a core
/// really cannot do without is listed: where a core has a built-in replacement (Dreamcast, Saturn, the Amiga, the Atari 5200), or where
/// whether it is needed depends on the game (PC Engine CD, Neo Geo), nothing is demanded.
/// </summary>
public static class RetroArchFirmware
{
    /// <param name="Platform">The canonical platform key (see <see cref="PlatformCatalog"/>).</param>
    /// <param name="Cores">The cores that need it; empty when every core for the platform does.</param>
    /// <param name="Needs">What is needed: every group has to be met, and a group is met by any one of its files.</param>
    /// <param name="Description">What to tell the player is missing.</param>
    internal sealed record Rule(string Platform, string[] Cores, string[][] Needs, string Description);

    internal static readonly IReadOnlyList<Rule> Rules =
    [
        new("3do", ["opera_libretro"],
            [["panafz1.bin", "panafz10.bin", "panafz10-norsa.bin", "panafz10e-anvil.bin", "panafz10e-anvil-norsa.bin", "panafz1j.bin", "panafz1j-norsa.bin", "goldstar.bin", "sanyotry.bin", "3do_arcade_saot.bin"]],
            "a 3DO BIOS (for example panafz10.bin)"),
        new("pc-fx", [], [["pcfx.rom"]], "the PC-FX BIOS (pcfx.rom)"),
        new("segacd", ["genesis_plus_gx_libretro", "picodrive_libretro"], [["bios_CD_U.bin", "bios_CD_E.bin", "bios_CD_J.bin"]],
            "a Sega CD BIOS (bios_CD_U.bin, bios_CD_E.bin or bios_CD_J.bin, to match the game's region)"),
        new("philips-cd-i", [], [["cdimono1.zip", "cdimono2.zip", "cdibios.zip"]], "a CD-i BIOS (cdimono1.zip)"),
        new("intellivision", [], [["exec.bin"], ["grom.bin"]], "the Intellivision BIOS (exec.bin and grom.bin)"),
        new("colecovision", ["gearcoleco_libretro"], [["colecovision.rom", "coleco.rom", "os7.u2"]], "the ColecoVision BIOS (colecovision.rom)"),
        // O2EM looks for o2rom.bin in the system folder and its retro_load_game returns false when the file is missing or under 1 KB
        // (libretro-o2em, libretro.c: load_bios), so the game cannot start without it. The core option for the Videopac+ BIOS files is not set here.
        new("odyssey-2", ["o2em_libretro"], [["o2rom.bin"]], "the Odyssey 2 BIOS (o2rom.bin)"),
    ];

    /// <summary>
    /// What to tell the player when <paramref name="core"/> needs firmware for the platform that is not among
    /// <paramref name="biosFiles"/> (the files the server has for it); null when nothing is missing or nothing is needed.
    /// </summary>
    public static string? Problem(string platformSlug, string? core, string platformTitle, IReadOnlyList<string> biosFiles)
    {
        string platform = PlatformCatalog.Canonical(platformSlug);
        HashSet<string?> names = biosFiles.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (Rule rule in Rules)
        {
            if (rule.Platform != platform) continue;
            if (rule.Cores.Length > 0 && (core is null || !rule.Cores.Contains(core, StringComparer.OrdinalIgnoreCase))) continue;
            if (rule.Needs.All(group => group.Any(names.Contains))) continue;
            return $"{platformTitle} games need {rule.Description}, and your RomM server does not have it for this platform. " +
                   "Add it as firmware on the platform in RomM (the platforms page on the website lists the files each system needs), sync, and try again.";
        }
        return null;
    }
}
