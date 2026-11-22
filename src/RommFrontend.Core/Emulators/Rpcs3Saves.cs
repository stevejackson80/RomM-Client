using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// A PlayStation 3 game's saves are folders in the console's hard disk (<c>dev_hdd0/home/00000001/savedata/</c>), shared by
/// every game, each named after the game's title ID plus whatever the game adds ("BLUS30443-AUTOSAVE"...). Like PSP and
/// Xbox 360 saves here, they are staged: this game's own folders are copied in before it starts and the ones it changed are
/// copied back afterwards, into a per-game store that is what gets synced (as one zip).
/// </summary>
public static class Rpcs3Saves
{
    private static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(5);

    private static string SaveData(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "dev_hdd0", "home", "00000001", "savedata");

    private static string Store(LaunchContext ctx) => Path.Combine(ctx.Paths.Root, "saves", "rpcs3", ctx.RomId.ToString(), "savedata");

    /// <summary>The game's title ID, or null when it can't be read (an ISO, or no game folder yet).</summary>
    private static string? TitleId(LaunchContext ctx) =>
        Directory.Exists(ctx.RomPath) ? Rpcs3Games.TitleId(ctx.RomPath) : null;

    private static IEnumerable<string> GameFolders(string saveData, string titleId) =>
        Directory.Exists(saveData)
            ? Directory.GetDirectories(saveData).Where(d => Path.GetFileName(d).StartsWith(titleId, StringComparison.OrdinalIgnoreCase))
            : [];

    public static IReadOnlyList<SaveItem> Items(LaunchContext ctx) =>
        TitleId(ctx) is null ? [] : [new SaveItem("autosave", SaveKind.Save, Store(ctx), "rpcs3", IsFolder: true)];

    /// <summary>Puts this game's synced save folders where RPCS3 looks for them.</summary>
    public static void Restore(LaunchContext ctx)
    {
        string store = Store(ctx);
        if (!Directory.Exists(store)) return;
        foreach (string dir in Directory.GetDirectories(store))
        {
            string target = Path.Combine(SaveData(ctx), Path.GetFileName(dir));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            EmulatorSaves.CopyDirectory(dir, target);
        }
    }

    /// <summary>After the game closes: the save folders it wrote during the session are this game's, so copy them to its own store.</summary>
    public static void Capture(LaunchContext ctx, DateTime started)
    {
        if (TitleId(ctx) is not { } id) return;
        foreach (string? dir in GameFolders(SaveData(ctx), id).Where(d => ChangedSince(d, started)))
        {
            string target = Path.Combine(Store(ctx), Path.GetFileName(dir));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            EmulatorSaves.CopyDirectory(dir, target);
        }
    }

    /// <summary>For "start fresh": this game's save folders are removed from RPCS3's shared savedata folder.</summary>
    public static void Clear(LaunchContext ctx)
    {
        if (TitleId(ctx) is not { } id) return;
        foreach (string? dir in GameFolders(SaveData(ctx), id).ToList()) Directory.Delete(dir, true);
    }

    private static bool ChangedSince(string dir, DateTime since) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(f => File.GetLastWriteTime(f) >= since - ClockSlack);
}
