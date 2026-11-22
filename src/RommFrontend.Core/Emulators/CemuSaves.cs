using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// A Wii U game's saves live in Cemu's emulated storage (<c>mlc01/usr/save/00050000/&lt;title&gt;/</c>, holding the account's
/// <c>user</c> folder and <c>meta</c>), shared by every game like the console's own flash. Games come in several forms
/// (disc images, archives, unpacked folders) whose title is not always cheap to read, so, as with PSP saves, whichever game
/// save folders were written during a session are taken to be that game's: they are copied after it closes into a store of
/// its own, which is what gets synced (as one zip), and put back before the next start. Cemu's system folders beside them
/// (<c>00050010</c>, <c>system</c>) are never touched.
/// </summary>
public static class CemuSaves
{
    private static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(5);

    /// <summary>The kind of title (high half of the title ID) whose saves are games' saves.</summary>
    internal const string GameSaveKind = "00050000";

    /// <summary>Cemu in portable mode (and on Linux, where the app points its folders here) keeps all its data in "portable".</summary>
    internal static string SaveRoot(LaunchContext ctx) =>
        Path.Combine(ctx.InstallDir, "portable", "mlc01", "usr", "save", GameSaveKind);

    private static string Store(LaunchContext ctx) => Path.Combine(ctx.Paths.Root, "saves", "cemu", ctx.RomId.ToString(), "WiiUSave");

    public static IReadOnlyList<SaveItem> Items(LaunchContext ctx) =>
        [new SaveItem("autosave", SaveKind.Save, Store(ctx), "cemu", IsFolder: true)];

    /// <summary>Puts this game's synced save folders where Cemu looks for them.</summary>
    public static void Restore(LaunchContext ctx)
    {
        string store = Store(ctx);
        if (!Directory.Exists(store)) return;
        foreach (string title in Directory.GetDirectories(store))
        {
            string target = Path.Combine(SaveRoot(ctx), Path.GetFileName(title));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            EmulatorSaves.CopyDirectory(title, target);
        }
    }

    /// <summary>After the game closes: the save folders it wrote are this game's, so copy them into its own store.</summary>
    public static void Capture(LaunchContext ctx, DateTime started)
    {
        string all = SaveRoot(ctx);
        if (!Directory.Exists(all)) return;
        foreach (string? title in Directory.GetDirectories(all).Where(d => ChangedSince(d, started)))
        {
            string target = Path.Combine(Store(ctx), Path.GetFileName(title));
            if (Directory.Exists(target)) Directory.Delete(target, true);
            EmulatorSaves.CopyDirectory(title, target);
        }
    }

    /// <summary>For "start fresh": removes the save folders this game's store holds from Cemu's shared storage.</summary>
    public static void Clear(LaunchContext ctx)
    {
        string store = Store(ctx);
        if (!Directory.Exists(store)) return;
        foreach (string title in Directory.GetDirectories(store))
        {
            string target = Path.Combine(SaveRoot(ctx), Path.GetFileName(title));
            if (Directory.Exists(target)) Directory.Delete(target, true);
        }
    }

    private static bool ChangedSince(string dir, DateTime since) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(f => File.GetLastWriteTime(f) >= since - ClockSlack);
}
