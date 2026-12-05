using System.IO.Compression;
using System.Text.RegularExpressions;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// DOS games in DOSBox Pure, which mounts a game's ZIP as drive C:. A game sold by GOG keeps its files in one folder and comes with a DOSBox
/// setup (a ".conf" file) whose start lines mount that folder as C:, and the game's own settings expect that: Dungeon Keeper's KEEPER.CFG
/// says INSTALL_PATH=C:\. From the ZIP the folder is C:\DUNGEPER instead, so the game doesn't find its files and asks for its CD, although
/// DOSBox Pure has mounted the CD image (tried with the GOG release: from the ZIP it shows its "insert CD" picture; given the folder, it starts).
/// Such a ZIP is unpacked once beside the download and DOSBox Pure is given the game's folder, which it mounts as C: (and in which it finds
/// the CD image, as in a ZIP). The ZIP is kept, so the game is started from it as before when the folder can't be made or is lost. Any other ZIP is started as it is.
/// What the game writes to C: still goes to DOSBox Pure's own save file, not into the folder: C: is always a unionDrive over the content
/// with "&lt;name&gt;.pure.zip" in the save folder on top (dosbox_pure_libretro.cpp, DBP_GetSaveFile and the unionDrive made for C:).
/// </summary>
public static partial class DosGames
{
    /// <summary>The platform's slug.</summary>
    public const string Platform = "dos";

    /// <summary>The core DOS games are played in: the platform's core in <see cref="PlatformCatalog"/>.</summary>
    public static string Core => PlatformCatalog.DefaultCore(Platform)!;

    /// <summary>
    /// DOSBox Pure's library name, which RetroArch names its folder in "config" after (dosbox_pure_libretro.cpp, retro_get_system_info): its
    /// core override (<see cref="OverrideFile"/>) and per-game options (OdysseyGame.OptionsFile) go there.
    /// </summary>
    internal const string LibraryName = "DOSBox-pure";

    /// <summary>DOSBox Pure's core override, which RetroArch reads over retroarch.cfg whenever that core runs (tried: see <see cref="ApplyKeyboard"/>).</summary>
    internal static string OverrideFile(string installDir) => Path.Combine(installDir, "config", LibraryName, LibraryName + ".cfg");

    /// <summary>
    /// Hands DOSBox Pure the whole keyboard (DOS games and the Magnavox Odyssey). RetroArch keeps some letter keys for itself (R rewinds, I is
    /// a netplay key: config.def.keybinds.h) and doesn't pass them on, so at the DOS prompt "dir" came out as "d". Game Focus passes the whole
    /// keyboard to the core; "2" turns it on when the core asks for the keyboard (RETRO_ENVIRONMENT_SET_KEYBOARD_CALLBACK, which DOSBox Pure
    /// does; menu_driver.c and runloop.c, RetroArch 1.22.2). It blocks only hotkeys and keys mapped to the pad, so the pad's Start+Select still
    /// quits (input_driver_button_combo reads the pad's own buttons; read in the source, not tried with a pad). It goes in DOSBox Pure's core
    /// override, not retroarch.cfg, so every other core keeps whatever Game Focus the player chose; anything else in that file stays. Tried
    /// in RetroArch 1.22.2 with Game Focus off in retroarch.cfg: the log says it found the override and "Game Focus => ON".
    /// </summary>
    internal static void ApplyKeyboard(string installDir)
    {
        FlatCfg coreOverride = new(OverrideFile(installDir));
        coreOverride.Set("input_auto_game_focus", "2");
        coreOverride.Save();
    }

    /// <summary>The largest DOSBox setup file read: a real one is a few kilobytes (Dungeon Keeper's is 1.2 KB).</summary>
    internal const long MaxConfBytes = 64 * 1024;

    /// <summary>
    /// Written into the unpacked folder last, naming the download it came from and the game's folder, so a half-unpacked folder or one from an
    /// older download is never used.
    /// </summary>
    private const string StampName = ".unpacked-from";

    /// <summary>
    /// Where a ZIP is unpacked: "unpacked" in the game's own cache folder (CacheService.RomDirectoryOf), which goes when the game is removed
    /// from the cache. Never inside its "content" folder, where the cache unpacks a game downloaded as a folder: the cache picks the game to
    /// start by looking through all of "content" (CacheService.ResolveLaunchFile), and would then pick a CD image from the unpacked game
    /// instead of the ZIP. Both paths are turned into their long form first (Path.GetFullPath does that on Windows for a path with "~" in it):
    /// for a path with an accented letter AsciiLaunchPath may hand over the short 8.3 form, in which every long folder name is shortened,
    /// plain-letter ones too, so it wouldn't be found under the cache's folder as written. A ZIP outside the cache is unpacked beside itself.
    /// </summary>
    internal static string UnpackedRoot(string zipPath, string romsRoot)
    {
        string? gameDir = CacheService.RomDirectoryOf(Path.GetFullPath(zipPath), Path.GetFullPath(romsRoot));
        return Path.Combine(gameDir ?? Path.GetDirectoryName(zipPath)!, "unpacked");
    }

    /// <summary>
    /// The game's folder: named after the ZIP, with ".dos" added. RetroArch names a game's saves and states by cutting its whole path at the
    /// last dot (RetroArch 1.22.2, runloop.c, runloop_path_set_basename: strrchr on the full path, "Truncate path to last dot"), so a
    /// folder with no dot of its own would lose its name under a folder that has one ("~/.local" on Linux). With ".dos" the last dot is
    /// always the folder's own: saves keep the ZIP's name. DOSBox Pure mounts a path with an extension it doesn't know as a folder
    /// (DBP_Mount, its last case) and names its own save the same way. Tried: under "dotted.parent", RetroArch saved "Dungeon Keeper.state"
    /// and the game started. The Magnavox Odyssey gives DOSBox Pure a file in its folder instead (OdysseyGame), which starts that file at
    /// once; a DOS game is given the folder so DOSBox Pure shows its start menu.
    /// </summary>
    internal static string GameFolder(string zipPath, string romsRoot) =>
        Path.Combine(UnpackedRoot(zipPath, romsRoot), Path.GetFileNameWithoutExtension(zipPath) + ".dos");

    private static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a DOS game in DOSBox Pure (another core would get the ZIP as it is).</summary>
    private static bool IsDosBoxPure(string platformSlug, string? core) => PlatformCatalog.Canonical(platformSlug) == Platform && IsCore(core);

    /// <summary>True for DOSBox Pure's core name, on any platform (the Magnavox Odyssey runs in it too).</summary>
    public static bool IsCore(string? core) => string.Equals(core, Core, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this launch is a DOS game in DOSBox Pure.</summary>
    public static bool Applies(LaunchContext ctx) => IsDosBoxPure(ctx.PlatformSlug, EmulatorCatalog.CoreName(ctx));

    /// <summary>
    /// What DOSBox Pure is given for a DOS game: the game's folder when its ZIP has been unpacked (see <see cref="PrepareAsync"/>) and not
    /// downloaded again since, otherwise the path unchanged.
    /// </summary>
    public static string Resolve(string platformSlug, string? core, string romPath, string romsRoot)
    {
        if (!IsDosBoxPure(platformSlug, core) || !IsZip(romPath) || !File.Exists(romPath)) return romPath;
        string root = UnpackedRoot(romPath, romsRoot);
        string stamp = Path.Combine(root, StampName);
        try
        {
            if (!File.Exists(stamp)) return romPath;
            // The stamp's first line is the download's, its second the folder's name. The folder is read from it rather than rebuilt with
            // GameFolder from the ZIP's path: it was named after the path PrepareAsync was given, which for an accented name is
            // AsciiLaunchPath's ASCII link, not the ZIP's own name. Both links share the stamp.
            string[] lines = File.ReadAllLines(stamp);
            if (lines.Length < 2 || lines[0] != Stamp(romPath) || !IsPlainName(lines[1])) return romPath;
            string folder = Path.Combine(root, lines[1]);
            return Directory.Exists(folder) ? folder : romPath;
        }
        // Read on every BuildContext (save sync, start, stop): a folder that can't be read now leaves the game on its ZIP rather than failing.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return romPath; }
    }

    /// <summary>What identifies a download: its size and when it was written (a new download from the server is a new file).</summary>
    private static string Stamp(string zipPath)
    {
        FileInfo info = new(zipPath);
        return $"{info.Length} {info.LastWriteTimeUtc.Ticks}";
    }

    /// <summary>
    /// The one folder a GOG game's ZIP keeps everything in, when a DOSBox setup directly inside it mounts that folder as C:; null for any
    /// other ZIP (files at the top, several folders, no such setup, names written with "\") or a file that isn't a ZIP.
    /// <paramref name="size"/> is what its files take once unpacked.
    /// </summary>
    internal static string? GogFolder(string zipPath, out long size)
    {
        size = 0;
        try
        {
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                string? top = null;
                bool mounted = false;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    // ZIP names use "/". One written with "\" would unpack on Linux as flat files named "a\b" (the cache's unpacking splits
                    // on "/" only), so it is started as it is, on every system alike.
                    string name = entry.FullName;
                    if (name.Contains('\\')) return null;
                    size += entry.Length;
                    int slash = name.IndexOf('/');
                    if (slash <= 0) return null;   // a file at the top: DOSBox Pure's C: is already what the game expects
                    string first = name[..slash];
                    if (!IsPlainName(first)) return null;
                    if (top is null) top = first;
                    else if (!first.Equals(top, StringComparison.Ordinal)) return null;
                    string rest = name[(slash + 1)..];
                    if (!mounted && !rest.Contains('/') && rest.EndsWith(".conf", StringComparison.OrdinalIgnoreCase) && entry.Length <= MaxConfBytes)
                    {
                        using (StreamReader reader = new(entry.Open()))
                        {
                            mounted = MountsItsFolderAsC(reader.ReadToEnd());
                        }
                    }
                }
                return mounted ? top : null;
            }
        }
        // Not a ZIP after all, one that can't be read now, or any other error reading it: start it as it is and let DOSBox Pure say what it
        // makes of it.
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    /// <summary>
    /// True for a folder name that stays one folder inside the unpacked one: not "." or "..", no drive ("C:"), nothing a file name can't hold.
    /// The ZIP comes from the player's own server, but its names are used as a path.
    /// </summary>
    internal static bool IsPlainName(string name) =>
        name.Length > 0 && name is not ("." or "..") && name == Path.GetFileName(name) && !name.Contains(':')
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    /// <summary>
    /// True when a DOSBox setup's [autoexec] lines mount the setup's own folder as C:. GOG writes it as <c>mount C ".\"</c> (Dungeon Keeper)
    /// or <c>mount C ".."</c>. A relative path in a mount line is taken from DOSBox's working folder, not the .conf's: GOG's shortcut starts
    /// DOSBox in the game's folder, or in a DOSBOX folder inside it for the setups that write "..", so both mean the game's folder. No game
    /// with ".." has been tried.
    /// </summary>
    internal static bool MountsItsFolderAsC(string conf)
    {
        bool autoexec = false;
        foreach (string raw in conf.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) autoexec = line.Equals("[autoexec]", StringComparison.OrdinalIgnoreCase);
            else if (autoexec && MountC().IsMatch(line)) return true;
        }
        return false;
    }

    [GeneratedRegex("""^@?mount\s+c\s+"?\.\.?[\\/]?"?(\s|$)""", RegexOptions.IgnoreCase)]
    private static partial Regex MountC();

    /// <summary>
    /// Unpacks a GOG game's ZIP once, beside it, with the game's folder at the top of what is unpacked (see <see cref="Resolve"/>). Anything
    /// else needs nothing: another ZIP, a game already unpacked from this download, or a game the cache already unpacked.
    /// </summary>
    public static Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string zip = ctx.RomPath;   // already resolved: a ZIP here has not been unpacked since it was downloaded
        if (!IsZip(zip) || !File.Exists(zip)) return Task.CompletedTask;
        return Task.Run(() =>
        {
            string root = UnpackedRoot(zip, ctx.Paths.Roms);
            string failed = root + ".failed";
            if (File.Exists(failed) && ReadOrNull(failed) == Stamp(zip)) return;   // this download failed to unpack before: start the ZIP
            if (GogFolder(zip, out long size) is not { } top) return;   // read here, off the caller's thread: a GOG ZIP can hold thousands of files
            // Not enough space: start the ZIP now rather than unpack most of it first; tried again next start. An older unpacked copy, which
            // goes before this one is unpacked, counts as free.
            if (!Fits(root, size - SizeOf(root))) return;
            ct.ThrowIfCancellationRequested();
            progress?.Report(("Unpacking the DOS game", double.NaN));
            string partial = root + ".partial";
            try
            {
                if (Directory.Exists(partial)) Directory.Delete(partial, true);
                if (Directory.Exists(root)) Directory.Delete(root, true);
                CacheService.ExtractArchive(zip, partial, ct);
                // Missing after all, which GogFolder's checks should rule out: the ZIP is started as it is, and this download isn't unpacked
                // again at every start.
                string unpacked = Path.Combine(partial, top);
                if (!Directory.Exists(unpacked)) { Directory.Delete(partial, true); File.WriteAllText(failed, Stamp(zip)); return; }
                Directory.CreateDirectory(root);
                Directory.Move(unpacked, GameFolder(zip, ctx.Paths.Roms));
                Directory.Delete(partial, true);
                File.WriteAllLines(Path.Combine(root, StampName), [Stamp(zip), Path.GetFileName(GameFolder(zip, ctx.Paths.Roms))]);
            }
            // A full disk, a file held open for a moment, or no access: the ZIP is started as it was before, rather than the game not
            // starting, and the next start tries again. With no stamp written, Resolve keeps handing DOSBox Pure the ZIP.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                TryDelete(partial);
                TryDelete(root);
            }
            // Anything else: a damaged or encrypted entry, a compression method SharpCompress can't read, a name that leaves the folder, or
            // an error nobody foresaw. The ZIP is started as before, rather than the game not starting with a raw message (as PlayService's
            // change check does); retrying won't help, so the failure is remembered and this download isn't unpacked again at every start.
            // A new download tries again. Cancelling still cancels.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                TryDelete(partial);
                TryDelete(root);
                try { File.WriteAllText(failed, Stamp(zip)); }
                catch (Exception writeEx) when (writeEx is IOException or UnauthorizedAccessException) { }
            }
        }, ct);
    }

    /// <summary>
    /// Whether <paramref name="bytes"/> fit on the drive that holds <paramref name="folder"/>, with 64 MB to spare for the rest of the system.
    /// The drive is the one whose root is the longest start of the folder's path (on Linux, the mount it is on). True when that can't be told.
    /// </summary>
    internal static bool Fits(string folder, long bytes)
    {
        try
        {
            string full = Path.GetFullPath(folder);
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            DriveInfo? drive = DriveInfo.GetDrives()
                .Where(d => IsUnder(full, d.RootDirectory.FullName, comparison) && d.IsReady)
                .MaxBy(d => d.RootDirectory.FullName.Length);
            return drive is null || drive.AvailableFreeSpace >= bytes + 64L * 1024 * 1024;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="root"/> or inside it. A Linux mount's root has no closing "/" ("/home"), so the
    /// root is compared with one added: "/homework" is not on "/home".
    /// </summary>
    internal static bool IsUnder(string path, string root, StringComparison comparison)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(root);
        if (path.Equals(trimmed, comparison) || path.Equals(root, comparison)) return true;
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, comparison);
    }

    /// <summary>What the files in a folder take, or 0 when there is no folder or it can't be read now.</summary>
    private static long SizeOf(string folder)
    {
        try { return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>A small file's text, or null if it can't be read now.</summary>
    private static string? ReadOrNull(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Removes a half-unpacked folder if it can; one that can't be removed now is cleared on the next try.</summary>
    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
