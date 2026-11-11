using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Where each emulator keeps a game's save data, and how it is gathered up for syncing. Emulators that write to a place
/// shared by every game (PSP SAVEDATA, Xenia's content folder) are staged: the game's own files are copied in before
/// launch and the files that changed are copied back out afterwards, into a per-game folder that is what gets synced.
/// </summary>
public static class EmulatorSaves
{
    private static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(5);

    /// <summary>File name safe on Windows, the way the emulators themselves tidy a title for a file name.</summary>
    public static string SafeFileName(string name)
    {
        return new string(name.Select(c => IsUnsafeInFileName(c) ? '_' : c).ToArray());
    }

    /// <summary>The set Windows refuses, on every system: saves are shared between machines, so a name must come out the same everywhere.</summary>
    internal static bool IsUnsafeInFileName(char c) => c < 32 || "<>:\"/\\|?*".Contains(c);

    private static string FileTitle(string romPath) => Path.GetFileNameWithoutExtension(romPath);

    private static string Store(LaunchContext ctx, string emulator, string kind = "") =>
        Path.Combine(ctx.Paths.Root, "saves", emulator, ctx.RomId.ToString(), kind);

    /// <summary>Copies the newest file in <paramref name="dir"/> matching <paramref name="pattern"/> that changed since <paramref name="since"/>.</summary>
    internal static bool CopyNewestSince(string dir, string pattern, DateTime since, string dest)
    {
        if (!Directory.Exists(dir)) return false;
        var newest = new DirectoryInfo(dir).GetFiles(pattern)
            .Where(f => f.LastWriteTime >= since - ClockSlack)
            .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        if (newest is null) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(newest.FullName, dest, overwrite: true);
        return true;
    }

    internal static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(dst, Path.GetRelativePath(src, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
        }
    }

    private static bool ChangedSince(string dir, DateTime since) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(f => File.GetLastWriteTime(f) >= since - ClockSlack);

    // ------------------------------------------------------------------ DuckStation (PlayStation)

    /// <summary>One memory card per game, named after the game file, so a card belongs to exactly one RomM game.</summary>
    public static string DuckStationCard(LaunchContext ctx) =>
        Path.Combine(ctx.InstallDir, "memcards", SafeFileName(FileTitle(ctx.RomPath)) + "_1.mcd");

    public static string DuckStationResume(LaunchContext ctx) => Path.Combine(Store(ctx, "duckstation"), "resume.sav");

    public static IReadOnlyList<SaveItem> DuckStation(LaunchContext ctx) =>
    [
        new SaveItem("autosave", SaveKind.Save, DuckStationCard(ctx), "duckstation"),
        new SaveItem("autostate", SaveKind.State, DuckStationResume(ctx), "duckstation"),
    ];

    /// <summary>DuckStation writes "&lt;serial&gt;_resume.sav" when a game closes; keep this game's copy under our own name.</summary>
    public static void DuckStationCapture(LaunchContext ctx, DateTime started) =>
        CopyNewestSince(Path.Combine(ctx.InstallDir, "savestates"), "*resume.sav", started, DuckStationResume(ctx));

    // ------------------------------------------------------------------ PCSX2 (PlayStation 2)

    public static string Pcsx2CardName(LaunchContext ctx) => $"romm-{ctx.RomId}.ps2";
    public static string Pcsx2Resume(LaunchContext ctx) => Path.Combine(Store(ctx, "pcsx2"), "resume.p2s");

    public static IReadOnlyList<SaveItem> Pcsx2(LaunchContext ctx) =>
    [
        new SaveItem("autosave", SaveKind.Save, Path.Combine(ctx.InstallDir, "memcards", Pcsx2CardName(ctx)), "pcsx2"),
        new SaveItem("autostate", SaveKind.State, Pcsx2Resume(ctx), "pcsx2"),
    ];

    public static void Pcsx2Capture(LaunchContext ctx, DateTime started) =>
        CopyNewestSince(Path.Combine(ctx.InstallDir, "sstates"), "*.resume.p2s", started, Pcsx2Resume(ctx));

    // ------------------------------------------------------------------ PPSSPP (PSP)

    private static string PpssppSaveData(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "memstick", "PSP", "SAVEDATA");
    private static string PpssppStore(LaunchContext ctx) => Store(ctx, "ppsspp", "SAVEDATA");

    public static IReadOnlyList<SaveItem> Ppsspp(LaunchContext ctx) =>
        [new SaveItem("autosave", SaveKind.Save, PpssppStore(ctx), "ppsspp", IsFolder: true)];

    /// <summary>Puts this game's save folders where PPSSPP looks for them.</summary>
    public static void PpssppRestore(LaunchContext ctx)
    {
        var store = PpssppStore(ctx);
        if (!Directory.Exists(store)) return;
        foreach (var dir in Directory.GetDirectories(store))
        {
            var target = Path.Combine(PpssppSaveData(ctx), Path.GetFileName(dir));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            CopyDirectory(dir, target);
        }
    }

    /// <summary>Whichever save folders the game wrote during the session are this game's: copy them to its own store.</summary>
    public static void PpssppCapture(LaunchContext ctx, DateTime started)
    {
        var all = PpssppSaveData(ctx);
        if (!Directory.Exists(all)) return;
        foreach (var dir in Directory.GetDirectories(all).Where(d => ChangedSince(d, started)))
        {
            var target = Path.Combine(PpssppStore(ctx), Path.GetFileName(dir));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            CopyDirectory(dir, target);
        }
    }

    /// <summary>Removes the folders this game's synced store holds from PPSSPP's shared SAVEDATA folder.</summary>
    public static void PpssppClear(LaunchContext ctx)
    {
        var store = PpssppStore(ctx);
        if (!Directory.Exists(store)) return;
        foreach (var dir in Directory.GetDirectories(store))
        {
            var target = Path.Combine(PpssppSaveData(ctx), Path.GetFileName(dir));
            if (Directory.Exists(target)) Directory.Delete(target, true);
        }
    }

    // ------------------------------------------------------------------ melonDS (Nintendo DS)

    /// <summary>melonDS keeps the battery save as "&lt;game&gt;.sav" beside the game file.</summary>
    public static IReadOnlyList<SaveItem> MelonDs(LaunchContext ctx) =>
        [new SaveItem("autosave", SaveKind.Save, Path.ChangeExtension(ctx.RomPath, ".sav"), "melonds")];

    // ------------------------------------------------------------------ xemu (Xbox)

    /// <summary>This game's own hard disk image (the original Xbox keeps its saves on the disk).</summary>
    public static string XemuDisk(LaunchContext ctx) =>
        Path.Combine(ctx.InstallDir, "xbox", ctx.RomId > 0 ? $"hdd-{ctx.RomId}.qcow2" : "hdd.qcow2");

    public static IReadOnlyList<SaveItem> Xemu(LaunchContext ctx) =>
        [new SaveItem("autosave", SaveKind.Save, XemuDisk(ctx), "xemu")];

    // ------------------------------------------------------------------ Azahar (Nintendo 3DS)

    // Azahar's SD card lives under user/sdmc, with all-zero console ids.
    private const string ZeroId = "00000000000000000000000000000000";

    private static string AzaharSd(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "user", "sdmc", "Nintendo 3DS", ZeroId, ZeroId);

    /// <summary>The game's cartridge save: the title/&lt;category&gt;/&lt;id&gt;/data folder of Azahar's SD card.</summary>
    public static string? AzaharSaveFolder(LaunchContext ctx) =>
        N3dsRom.ProgramId(ctx.RomPath) is { } id
            ? Path.Combine(AzaharSd(ctx), "title", ((uint)(id >> 32)).ToString("x8"), ((uint)id).ToString("x8"), "data")
            : null;

    /// <summary>Games that keep their save in extra data (named after the title's unique id) rather than the cartridge save.</summary>
    public static string? AzaharExtData(LaunchContext ctx) =>
        N3dsRom.ProgramId(ctx.RomPath) is { } id
            ? Path.Combine(AzaharSd(ctx), "extdata", "00000000", (((uint)id) >> 8).ToString("X8"))
            : null;

    /// <summary>Azahar's quick-save slot (slot 0) for this game.</summary>
    public static string? AzaharState(LaunchContext ctx) =>
        N3dsRom.ProgramId(ctx.RomPath) is { } id
            ? Path.Combine(ctx.InstallDir, "user", "states", $"{id:X16}.00.cst")
            : null;

    public static IReadOnlyList<SaveItem> Azahar(LaunchContext ctx)
    {
        var items = new List<SaveItem>();
        if (AzaharSaveFolder(ctx) is { } save) items.Add(new SaveItem("autosave", SaveKind.Save, save, "azahar", IsFolder: true));
        if (AzaharExtData(ctx) is { } ext) items.Add(new SaveItem("extdata", SaveKind.Save, ext, "azahar", IsFolder: true));
        if (AzaharState(ctx) is { } state) items.Add(new SaveItem("autostate", SaveKind.State, state, "azahar"));
        return items;
    }

    // ------------------------------------------------------------------ Xenia (Xbox 360)

    private static string XeniaContent(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "content");
    private static string XeniaStore(LaunchContext ctx) => Store(ctx, "xenia", "content");

    /// <summary>The parts of a game's folder in Xenia's content tree that hold the player's own saves.</summary>
    private static readonly string[] XeniaSaveParts = ["00000001", "Headers"];

    public static IReadOnlyList<SaveItem> Xenia(LaunchContext ctx) =>
        [new SaveItem("autosave", SaveKind.Save, XeniaStore(ctx), "xenia", IsFolder: true)];

    /// <summary>
    /// Saves are stored by title ID without the profile's XUID (a different computer has a different offline profile),
    /// so on launch they are put under whichever profile this computer signs in.
    /// </summary>
    public static void XeniaRestore(LaunchContext ctx)
    {
        var store = XeniaStore(ctx);
        if (!Directory.Exists(store)) return;
        var xuid = XeniaProfile.FindExisting(XeniaContent(ctx));
        if (xuid is null) return;
        foreach (var title in Directory.GetDirectories(store))
        {
            var target = Path.Combine(XeniaContent(ctx), xuid, Path.GetFileName(title));
            foreach (var part in XeniaSaveParts)
            {
                var from = Path.Combine(title, part);
                if (!Directory.Exists(from)) continue;
                var to = Path.Combine(target, part);
                if (Directory.Exists(to)) Directory.Delete(to, true);
                CopyDirectory(from, to);
            }
        }
    }

    /// <summary>Removes the parts this game's synced store holds from the profile's content folder.</summary>
    public static void XeniaClear(LaunchContext ctx)
    {
        var store = XeniaStore(ctx);
        var xuid = XeniaProfile.FindExisting(XeniaContent(ctx));
        if (xuid is null || !Directory.Exists(store)) return;
        foreach (var title in Directory.GetDirectories(store))
            foreach (var part in XeniaSaveParts)
            {
                var target = Path.Combine(XeniaContent(ctx), xuid, Path.GetFileName(title), part);
                if (Directory.Exists(target)) Directory.Delete(target, true);
            }
    }

    /// <summary>Whichever title folder the game wrote during the session is this game's.</summary>
    public static void XeniaCapture(LaunchContext ctx, DateTime started)
    {
        var xuid = XeniaProfile.FindExisting(XeniaContent(ctx));
        if (xuid is null) return;
        var profile = Path.Combine(XeniaContent(ctx), xuid);
        foreach (var title in Directory.GetDirectories(profile).Where(d => XeniaGameConfigs.IsTitleId(Path.GetFileName(d)) && Path.GetFileName(d) != "FFFE07D1"))
        {
            foreach (var part in XeniaSaveParts)
            {
                var from = Path.Combine(title, part);
                if (!Directory.Exists(from) || !ChangedSince(from, started)) continue;
                var to = Path.Combine(XeniaStore(ctx), Path.GetFileName(title), part);
                if (Directory.Exists(to)) Directory.Delete(to, true);
                CopyDirectory(from, to);
            }
        }
    }
}
