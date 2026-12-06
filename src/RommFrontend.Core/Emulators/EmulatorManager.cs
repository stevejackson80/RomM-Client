using System.Diagnostics;
using System.IO.Compression;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>Resolves, installs, configures and launches emulators.</summary>
public sealed partial class EmulatorManager(AppPaths paths, AppSettings settings, EmulatorHost? hostOverride = null, Action? settingsChanged = null, HttpClient? httpOverride = null)
{
    /// <summary>The system emulators are set up for (this one, unless a test says otherwise).</summary>
    public EmulatorHost Host => hostOverride ?? EmulatorHost.Current;

    private static readonly HttpClient SharedHttp = CreateHttp();

    /// <summary>The client downloads and update checks use (a test can give its own, so none of them reaches the internet).</summary>
    private HttpClient Http => httpOverride ?? SharedHttp;

    private static HttpClient CreateHttp()
    {
        HttpClient h = new() { Timeout = Timeout.InfiniteTimeSpan };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
        return h;
    }

    public string InstallDir(EmulatorDefinition e) => Path.Combine(paths.Emulators, e.Id);

    public string? FindExe(EmulatorDefinition e)
    {
        string dir = InstallDir(e);
        if (!Directory.Exists(dir)) return null;
        string name = e.ExeNameFor(Host);
        string direct = Path.Combine(dir, name);
        if (File.Exists(direct)) return direct;
        // Hidden folders and links are skipped: the private XDG folders (see PrepareLinuxData) link back into the install.
        EnumerationOptions options = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        return Directory.EnumerateFiles(dir, name, options).FirstOrDefault() ?? FindOldExe(e);
    }

    // The program of an earlier packaging, which keeps working until an update has put the current one in.
    private string? FindOldExe(EmulatorDefinition e)
    {
        if (!Host.IsLinux || e.Linux is not { OldDataFolder: { } folder, OldExeName: { } name }) return null;
        string old = Path.GetFullPath(Path.Combine(InstallDir(e), folder, name));
        return File.Exists(old) ? old : null;
    }

    /// <summary>The options to offer for an emulator: those the installed build has a use for.</summary>
    public IReadOnlyList<EmulatorOption> OptionsFor(EmulatorDefinition e) =>
        e.LacksOption is not { } lacks ? e.Options : e.Options.Where(o => !lacks(FindExe(e), o.Id)).ToList();

    // Tests stand in for running a downloaded AppImage, which only Linux can do.
    internal Func<string, string, Task>? UnpackOverride { get; set; }

    private string? CorePath(EmulatorDefinition e, string? core) =>
        core is null ? null : Path.Combine(InstallDir(e), "cores", core + "." + Host.LibraryExtension);

    /// <summary>
    /// What a game's saves and resume points are filed under on the server for an emulator: its id ("dolphin"), and for RetroArch
    /// "retroarch-genesis_plus_gx", "retroarch-picodrive" and so on for RetroArch (one per core). Progress made with one is
    /// not seen by another, which is why changing the emulator warns first.
    /// </summary>
    public static string SaveIdentity(EmulatorRequirement req) =>
        req.Emulator.IsRetroArch ? RetroArchIdentityFor(req.Core ?? PlatformCatalog.DefaultCore(req.PlatformSlug)) : req.Emulator.Id;

    /// <summary>The name older versions filed RetroArch's usual core under ("retroarch"); null for any other emulator or core.</summary>
    public static string? LegacySaveIdentity(EmulatorRequirement req) =>
        req.Emulator.IsRetroArch && (req.Core is null || req.Core == PlatformCatalog.LegacyCore(req.PlatformSlug)) ? "retroarch" : null;

    /// <summary>
    /// What the server files RetroArch's saves under: the core's plain name ("stella2014", "genesis_plus_gx"), exactly as RomM's web player files
    /// what it saves, so the two share one set of saves and states.
    /// </summary>
    internal static string RetroArchIdentityFor(string? core) =>
        string.IsNullOrEmpty(core) ? "retroarch" : core.Replace("_libretro", "");

    /// <summary>
    /// The name of the game file the chosen core can't open (see <see cref="PlatformCatalog.CannotOpen"/>), or null when it can. A ZIP is
    /// looked into, because RetroArch unpacks it and hands the core the file inside; only the entry names are read.
    /// </summary>
    public static string? FileTheCoreCannotOpen(EmulatorRequirement req, string romPath)
    {
        if (req.Core is not { } core) return null;
        if (PlatformCatalog.CannotOpen(core, romPath)) return Path.GetFileName(romPath);
        if (!string.Equals(Path.GetExtension(romPath), ".zip", StringComparison.OrdinalIgnoreCase) || !File.Exists(romPath)) return null;
        try
        {
            using (ZipArchive zip = ZipFile.OpenRead(romPath))
            {
                return zip.Entries.Select(e => e.Name).FirstOrDefault(name => PlatformCatalog.CannotOpen(core, name));
            }
        }
        catch (InvalidDataException) { return null; }   // not a ZIP after all: let the core say what it makes of it
    }

    /// <summary>What they were filed under before that ("retroarch-stella2014"): still recognised, and re-filed under the new name when next uploaded.</summary>
    internal static string? RetroArchFormerIdentityFor(string? core) =>
        string.IsNullOrEmpty(core) ? null : "retroarch-" + core.Replace("_libretro", "");

    /// <summary>What plays a game: its own choice, else its platform's, else the default (pass romId 0 for the platform alone).</summary>
    public EmulatorRequirement? GetRequirement(string platformSlug, int romId = 0)
    {
        EmulatorChoiceInfo? chosen = EmulatorCatalog.Resolve(platformSlug, romId > 0 ? settings.EmulatorForGame(romId) : null, settings.EmulatorForPlatform(platformSlug), Host);
        if (chosen is null) return null;
        EmulatorDefinition e = chosen.Emulator;
        string? core = chosen.Choice.Core;
        bool installed = FindExe(e) != null && (core is null || File.Exists(CorePath(e, core)));
        return new EmulatorRequirement(e, platformSlug, core, installed);
    }

    /// <summary>
    /// How much has to be downloaded for this requirement, in words: the emulator's size. For RetroArch's cores, which come in one large
    /// archive of the stable release (kept once it is here), the size of that unless it has already been downloaded.
    /// </summary>
    public string DownloadSize(EmulatorRequirement req)
    {
        if (!req.Emulator.IsRetroArch || req.Core is null) return req.Emulator.ApproxSizeFor(Host);
        bool cached = Directory.Exists(CoresCache) && (Directory.EnumerateFiles(CoresCache, $"*-{Host.BuildbotFolder}-RetroArch_cores.7z").Any()
            || Directory.EnumerateDirectories(CoresCache, $"*-{Host.BuildbotFolder}").Any(d => Directory.EnumerateFiles(d, "*.zip").Any()));
        bool frontendHere = FindExe(req.Emulator) is not null;
        return cached ? (frontendHere ? "a few MB" : req.Emulator.ApproxSizeFor(Host))
            : frontendHere ? "~230 MB, all of RetroArch's cores, kept for the next one" : $"{req.Emulator.ApproxSizeFor(Host)} and ~230 MB of cores, kept for the next one";
    }

    private string CoresCache => Path.Combine(paths.Emulators, ".cores");

    public async Task InstallAsync(EmulatorRequirement req, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        EmulatorDefinition e = req.Emulator;
        string dir = InstallDir(e);

        if (FindExe(e) is null)
        {
            progress?.Report(($"Locating {e.Name}…", double.NaN));
            LatestBuild latest = await e.SourceFor(Host).ResolveBuildAsync(Http, ct);
            await DownloadAndExtractAsync(latest.Url, latest.FileName, dir, $"Downloading {e.Name}", progress, ct);
            if (Host.IsLinux && e.Linux?.AppImage is { } image)
                await UnpackAsync(e, dir, image, progress, ct);
            if (FindExe(e) is not { } installed)
                throw new InvalidOperationException($"{e.Name} was installed but {e.ExeNameFor(Host)} was not found in the package.");
            MakeExecutable(installed);
            MarkStable(e);
            RecordInstalled(e.Id);
            RecordVersion(e.Id, latest.Label);

            if (e.IsRetroArch)
                await DownloadAndExtractAsync("https://buildbot.libretro.com/assets/frontend/info.zip", "info.zip",
                    Path.Combine(dir, "info"), "Downloading core info", progress, ct, flatten: false);
        }

        if (req.Core is { } core && !File.Exists(CorePath(e, core)))
            await InstallCoresAsync(e, [core], progress, ct);
    }

    /// <summary>
    /// Puts RetroArch cores in place from libretro's stable release. The stable build keeps all of a release's cores in one big solid archive
    /// (there is no stable download of a single core), and a solid archive has to be decoded from the front whichever core is wanted, which takes
    /// about half a minute. So that happens once: the archive is downloaded, and every core the app can offer is saved as a small zip of its
    /// own (the one wanted first, the rest while the player carries on), after which the big archive is deleted and any core is a fraction of a
    /// second away.
    /// </summary>
    private async Task InstallCoresAsync(EmulatorDefinition e, IReadOnlyCollection<string> cores, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        progress?.Report(("Locating the RetroArch cores\u2026", double.NaN));
        LatestBuild build = await new LibretroStable(Host.BuildbotFolder, "RetroArch_cores.7z").ResolveBuildAsync(Http, ct);
        string dir = CoreZipsDir(build.Label!);
        bool Have(string core) => File.Exists(CoreZipPath(dir, core));
        if (!cores.All(Have)) await MakeCoreZipsAsync(build, dir, cores, progress, ct);

        MarkStable(e);   // before recording the cores, so they count as stable
        foreach (string core in cores)
        {
            string to = CorePath(e, core)!;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            progress?.Report(("Installing " + PlatformCatalog.CoreLabel(core), double.NaN));
            await Task.Run(() =>
            {
                using (ZipArchive zip = ZipFile.OpenRead(CoreZipPath(dir, core)))
                {
                    using (Stream from = zip.Entries[0].Open())
                    {
                        using (FileStream output = File.Create(to + ".part"))
                        {
                            from.CopyTo(output);
                        }
                        File.Move(to + ".part", to, overwrite: true);
                    }
                }
            }, ct);
            RecordInstalled(CoreKey(e, core));
            RecordVersion(CoreKey(e, core), build.Label);
        }
    }

    /// <summary>Where one release's cores are kept, a zip each ("genesis_plus_gx_libretro.dll.zip").</summary>
    private string CoreZipsDir(string label) => Path.Combine(CoresCache, $"{label}-{Host.BuildbotFolder}");

    private string CoreZipPath(string dir, string core) => Path.Combine(dir, core + "." + Host.LibraryExtension + ".zip");

    /// <summary>Every core the app can offer: these are the ones kept.</summary>
    private static IEnumerable<string> CatalogCores => PlatformCatalog.RetroArchCoreOptions.Values.SelectMany(c => c).Distinct();

    private Task? _coreWork;   // saving the rest of the cores, carried on after the one that was wanted is ready

    /// <summary>
    /// Makes sure the wanted cores are in <paramref name="dir"/> as zips: downloads the release's archive (unless it is still here from an
    /// interrupted run), then decodes it once, saving every core the app can offer. Returns as soon as the wanted ones are saved; the rest carry on.
    /// </summary>
    private async Task MakeCoreZipsAsync(LatestBuild build, string dir, IReadOnlyCollection<string> cores, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        bool Have(string core) => File.Exists(CoreZipPath(dir, core));

        // an earlier install may still be saving the rest: wait for what is wanted to appear rather than start a second pass
        while (_coreWork is { IsCompleted: false } running && !cores.All(Have))
        {
            progress?.Report(("Unpacking the cores (one time only)\u2026", double.NaN));
            await Task.WhenAny(running, Task.Delay(300, ct));
            ct.ThrowIfCancellationRequested();
        }
        if (cores.All(Have)) return;

        string cache = CoresCache;
        string archive = Path.Combine(cache, $"{build.Label}-{Host.BuildbotFolder}-{build.FileName}");
        if (!File.Exists(archive))
        {
            // an older release's archive and cores are of no further use
            if (Directory.Exists(cache))
            {
                foreach (string old in Directory.GetFiles(cache)) { try { File.Delete(old); } catch (IOException) { } }
                foreach (string? oldDir in Directory.GetDirectories(cache).Where(d => !string.Equals(d, dir, StringComparison.OrdinalIgnoreCase))) { try { Directory.Delete(oldDir, true); } catch (IOException) { } }
            }
            Directory.CreateDirectory(cache);
            using (HttpResponseMessage resp = await Http.GetAsync(build.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                Progress<(long done, long? total)> p = new(x => progress?.Report(("Downloading the RetroArch cores (one large file, once)", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                await Api.HttpDownload.CopyToFileAsync(resp, archive + ".part", p, ct);
                File.Move(archive + ".part", archive, overwrite: true);
            }
        }

        TaskCompletionSource ready = new();
        bool reporting = true;
        using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            CancellationToken token = linked.Token;
            Task work = Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    Dictionary<string, string> files = CatalogCores.Concat(cores).Distinct().ToDictionary(c => c + "." + Host.LibraryExtension, c => c, StringComparer.OrdinalIgnoreCase);
                    CacheService.ForEachFile(archive, token, (key, open) =>
                    {
                        string name = Path.GetFileName(key);
                        if (!files.TryGetValue(name, out string? core)) return true;
                        string zipPath = CoreZipPath(dir, core);
                        if (!File.Exists(zipPath))
                        {
                            string tmp = zipPath + ".part";
                            using (FileStream fs = File.Create(tmp))
                            {
                                using (ZipArchive zip = new(fs, ZipArchiveMode.Create))
                                {
                                    using (Stream entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open())
                                    {
                                        using (Stream source = open())
                                        {
                                                source.CopyTo(entry);
                                        }
                                    }
                                }
                            }
                            File.Move(tmp, zipPath, overwrite: true);
                        }
                        if (cores.All(Have)) ready.TrySetResult();
                        return true;
                    }, fraction => { if (Volatile.Read(ref reporting)) progress?.Report(("Unpacking the cores, one time only (about half a minute)\u2026", fraction)); });
                    try { File.Delete(archive); } catch (IOException) { }   // every core is kept on its own now
                    if (!cores.All(Have)) ready.TrySetException(new InvalidOperationException($"{cores.First(c => !Have(c))} is not in RetroArch's stable release {build.Label}."));
                    else ready.TrySetResult();
                }
                catch (Exception ex) { ready.TrySetException(ex); }
            }, CancellationToken.None);
            _coreWork = work;
            _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            try { await ready.Task; }
            finally { Volatile.Write(ref reporting, false); }
        }
    }
    // Unpacks, and only then moves an earlier packaging's data: a download or unpack that fails leaves the old install working.
    private async Task UnpackAsync(EmulatorDefinition e, string dir, string image, IProgress<(string, double)>? progress, CancellationToken ct, bool merge = false)
    {
        if (UnpackOverride is { } unpack) await unpack(dir, image);
        else await UnpackAppImageAsync(dir, image, progress, ct, merge);
        if (e.Linux is { OldDataFolder: { } folder, OldExeName: { } program }) MoveOldData(dir, folder, program);
    }

    /// <summary>
    /// Brings what an earlier packaging of an emulator kept in a folder of its install (saves, settings) up to the install folder,
    /// where the current one looks. Its old program is left behind, and nothing already in the install folder is replaced.
    /// </summary>
    internal static void MoveOldData(string installDir, string oldFolder, string oldProgram)
    {
        string old = Path.Combine(installDir, oldFolder);
        if (!Directory.Exists(old)) return;
        foreach (string entry in Directory.GetFileSystemEntries(old))
        {
            string name = Path.GetFileName(entry);
            string target = Path.Combine(installDir, name);
            if (name == oldProgram || Path.Exists(target)) continue;
            Directory.Move(entry, target);   // moves files as well as folders
        }
    }

    /// <summary>The portable home folder that came with an unpacked AppImage, if there is one.</summary>
    internal static string? PortableHome(string installDir) =>
        Directory.Exists(installDir) ? Directory.GetDirectories(installDir, "*.AppImage.home").FirstOrDefault() : null;

    /// <summary>
    /// Unpacks an AppImage into the install folder (its own "--appimage-extract" does this without needing FUSE) and removes
    /// the image, so the program inside can be started directly.
    /// </summary>
    private async Task UnpackAppImageAsync(string installDir, string imageName, IProgress<(string, double)>? progress, CancellationToken ct, bool merge = false)
    {
        string image = Directory.EnumerateFiles(installDir, imageName, SearchOption.AllDirectories).FirstOrDefault()
            ?? throw new InvalidOperationException($"{imageName} was not found in the package.");
        MakeExecutable(image);
        progress?.Report(("Unpacking " + imageName, double.NaN));

        string root = Path.GetDirectoryName(image)!;
        ProcessStartInfo psi = new(image, "--appimage-extract") { WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using (Process process = Process.Start(psi) ?? throw new InvalidOperationException("Could not unpack " + imageName + "."))
        {
            _ = process.StandardOutput.ReadToEndAsync(ct);   // it lists every file; nobody needs the list, but the pipe must be drained
            Task<string> error = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Could not unpack {imageName}: {(await error).Trim()}");

            string unpacked = Path.Combine(root, "squashfs-root");
            if (!Directory.Exists(unpacked)) throw new InvalidOperationException($"Unpacking {imageName} produced nothing.");
            if (merge)
            {
                // An update: the new files go over the old ones (settings files and everything else already there are kept).
                CopyDirectory(unpacked, root, keepSettings: true);
                Directory.Delete(unpacked, true);
            }
            else
            {
                foreach (string entry in Directory.GetFileSystemEntries(unpacked))
                    Directory.Move(entry, Path.Combine(root, Path.GetFileName(entry)));
                Directory.Delete(unpacked);
            }
            File.Delete(image);
        }
    }

    /// <summary>Archives don't carry the "may be run" permission through extraction; a downloaded program needs it set on Linux.</summary>
    private void MakeExecutable(string path)
    {
        if (!Host.IsLinux || OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
    }

    private async Task DownloadAndExtractAsync(string url, string fileName, string destDir, string label,
        IProgress<(string, double)>? progress, CancellationToken ct, bool flatten = true, bool update = false)
    {
        // Stage inside the data folder (same volume as the destination) so the final step is a cheap move.
        string tmpDir = Path.Combine(paths.Downloads, "install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            string archive = Path.Combine(tmpDir, AppPaths.Safe(fileName));
            using (HttpResponseMessage resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                Progress<(long done, long? total)> p = new(x =>
                    progress?.Report((label, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                await Api.HttpDownload.CopyToFileAsync(resp, archive, p, ct);
            }
            if (fileName.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase))
            {
                // Not an archive: the AppImage itself is the download.
                Directory.CreateDirectory(destDir);
                File.Move(archive, Path.Combine(destDir, AppPaths.Safe(fileName)), overwrite: true);
                return;
            }
            progress?.Report(("Extracting " + fileName, double.NaN));
            string staging = Path.Combine(tmpDir, "x");
            await Task.Run(() => CacheService.ExtractArchive(archive, staging, ct), ct);
            File.Delete(archive); // free the download before the move

            // Packages often wrap everything in one top-level folder; strip it.
            string root = staging;
            while (flatten)
            {
                string[] dirs = Directory.GetDirectories(root);
                if (Directory.GetFiles(root).Length == 0 && dirs.Length == 1) root = dirs[0]; else break;
            }
            if (Directory.Exists(destDir)) CopyDirectory(root, destDir, keepSettings: update); // merging (adding a core, or updating in place)
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destDir)!);
                Directory.Move(root, destDir);
            }
        }
        finally { try { Directory.Delete(tmpDir, true); } catch { } }
    }

    /// <summary>The files an emulator keeps its settings in: an update never replaces one that already exists, so nothing the player or the app set is lost.</summary>
    internal static bool IsSettingsFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".ini" or ".toml" or ".yml" or ".yaml" or ".xml" or ".cfg" or ".conf" or ".json" or ".txt";

    private static void CopyDirectory(string src, string dst, bool keepSettings = false)
    {
        Directory.CreateDirectory(dst);
        foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(dst, Path.GetRelativePath(src, f));
            if (keepSettings && File.Exists(target) && IsSettingsFile(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
        }
    }

    internal LaunchContext BuildContext(EmulatorRequirement req, string exe, string romPath, IReadOnlyList<string> biosFiles, int romId, GamepadInfo? connectedPad = null, string? gameName = null)
    {
        EmulatorDefinition e = req.Emulator;
        // With the emulator's own controls nothing about the pad is written into its settings: it is built as if no pad were connected.
        GamepadInfo? gamepad = settings.ControllerModeFor(req.PlatformSlug) == Controllers.ControllerMode.Custom ? connectedPad : null;
        return new LaunchContext
        {
            RomId = romId,
            GameName = gameName,
            // RetroArch can't read a command line with accented letters in it (it exits at once), so give it plain ASCII paths.
            // A DOS game unpacked from its ZIP is started from its folder (see DosGames).
            RomPath = e.IsRetroArch ? AsciiLaunchPath.Resolve(DosGames.Resolve(req.PlatformSlug, req.Core, romPath, paths.Roms)) : e.ResolveRomPath?.Invoke(romPath) ?? romPath,
            InstallDir = Path.GetDirectoryName(exe)!,
            ExePath = exe,
            PlatformSlug = req.PlatformSlug,
            CorePath = CorePath(e, req.Core),   // the real path: shortened only where RetroArch reads it (see EmulatorCatalog.RetroArch.BuildArguments)
            Host = Host,
            Gamepad = gamepad,
            Controls = Controllers.ControllerMap.For(settings, gamepad, req.PlatformSlug),
            Toggles = Controllers.ControllerMap.Toggles(settings, gamepad, req.PlatformSlug),
            ControlsCustomised = Controllers.ControllerMap.Changed(settings, gamepad, req.PlatformSlug) > 0,
            ControlsRestore = gamepad is not null && Controllers.ControllerMap.Changed(settings, gamepad, req.PlatformSlug) == 0 && settings.AppliedConfigOptions.ContainsKey(ControlsRecord(e.Id, req.PlatformSlug)),
            WiiPointer = settings.WiiPointerFor(romId),
            ResumeEnabled = ResumePolicy.Resolve(settings, e, Host, req.PlatformSlug, romId).Enabled,
            ProcessEnvironment = WithPadMapping(LinuxEnvironment(e, Path.GetDirectoryName(exe)!), connectedPad),   // the emulator's own SDL still needs to see a pad SDL does not know
            PlayerName = settings.PlayerName,
            BiosFiles = biosFiles,
            Paths = paths,
        };
    }

    /// <summary>
    /// A pad SDL did not know, which the app gave a mapping from the controller database, is unknown to the emulators too (they use SDL as well).
    /// Its one mapping line is written to a file and named by SDL_GAMECONTROLLERCONFIG_FILE, which SDL reads in every emulator the app starts. A pad
    /// SDL already knows gets nothing: its behaviour must not change.
    /// </summary>
    internal IReadOnlyDictionary<string, string> WithPadMapping(IReadOnlyDictionary<string, string> environment, GamepadInfo? pad)
    {
        if (pad is not { FromDatabase: true, Mapping.Length: > 0 }) return environment;
        string file = Path.Combine(paths.SharedRoot, "controller-mapping.txt");
        try
        {
            Directory.CreateDirectory(paths.SharedRoot);
            File.WriteAllText(file, pad.Mapping + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return environment; }
        return new Dictionary<string, string>(environment) { ["SDL_GAMECONTROLLERCONFIG_FILE"] = file };
    }

    /// <summary>Gets the game file ready for this emulator (e.g. decrypting a 3DS game). A no-op for most emulators.</summary>
    public async Task PrepareRomAsync(EmulatorRequirement req, string romPath, IReadOnlyList<string> biosFiles,
        IProgress<(string stage, double fraction)>? progress, CancellationToken ct, int romId = 0)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.PrepareRom is null || (e.PrepareRomPlatforms is { } only && !only.Contains(PlatformCatalog.Canonical(req.PlatformSlug)))) return;
        if (FindExe(e) is not { } exe) return;
        await e.PrepareRom(BuildContext(req, exe, romPath, biosFiles, romId), progress, ct);
    }

    /// <summary>
    /// This game's save data on this computer (it need not exist yet). Empty when the emulator isn't covered. For RetroArch it first moves saves
    /// and states an earlier version kept under the core's short 8.3 name to where they belong (see EmulatorCatalog.CarryOverShortNameSaves), so
    /// the sync, the save menu and the warning before changing core all see this computer's progress before the game is next played.
    /// </summary>
    public IReadOnlyList<Saves.SaveItem> SaveItemsFor(EmulatorRequirement req, string romPath, int romId, string? gameName = null)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.SaveItems is null || FindExe(e) is not { } exe) return [];
        LaunchContext ctx = BuildContext(req, exe, romPath, [], romId, null, gameName);
        if (e.IsRetroArch) EmulatorCatalog.CarryOverShortNameSaves(ctx);
        // With resume off, the saved state is neither downloaded nor sent: only the game's own saves are synced.
        return e.SaveItems(ctx).Where(i => i.Kind != Saves.SaveKind.State || ctx.ResumeEnabled).ToList();
    }

    // ---------- downloadable content ----------

    /// <summary>Whether the emulator can use a game's downloadable content (so it is worth fetching it from the server).</summary>
    public static bool SupportsDlc(EmulatorRequirement req) => req.Emulator.InstallDlc is not null;

    /// <summary>
    /// Downloads the game's downloadable content (if the server has any and the emulator can use it) and puts it where the
    /// emulator looks. Content that is already here is not fetched again. Does nothing for a game or emulator without any. Returns what
    /// was done, including content that was left out because it was not right (null when there was nothing to do). With
    /// <paramref name="fetchMissing"/> false nothing is downloaded: only what is already here is installed (the player chose to leave
    /// what is new on the server).
    /// </summary>
    public async Task<DlcInstallResult?> EnsureDlcAsync(EmulatorRequirement req, RommRom rom, string romPath, CacheService cache,
        IProgress<(string stage, double fraction)>? progress, CancellationToken ct, bool fetchMissing = true)
    {
        if (!SupportsDlc(req) || RomFiles.ExtraFiles(rom, req.Emulator.UpdatesWithDlc).Count == 0) return null;
        string exe = FindExe(req.Emulator) ?? throw new InvalidOperationException($"{req.Emulator.Name} is not installed.");
        string? dir = await cache.EnsureDlcAsync(rom, progress, ct, req.Emulator.UpdatesWithDlc, fetchMissing);
        if (dir is null) return null;
        progress?.Report(("Installing extra content", double.NaN));
        return await req.Emulator.InstallDlc!(BuildContext(req, exe, romPath, [], rom.Id), dir, ct);
    }

    // ---------- what has changed on the server ----------

    /// <summary>How long the check for changes waits for the server before the game just starts.</summary>
    public static readonly TimeSpan ChangeCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// For a game that was downloaded earlier: asks the server what it holds for the game now and lists what is new or different from what
    /// is here, for what this emulator can use: the game's files; downloadable content (and updates, for Xenia); the updates on the server
    /// that RPCS3 does not have. Sony is not asked. Null when the server could not be reached in time, so the game just starts.
    /// The game must be ready (see <see cref="PrepareRomAsync"/>), since a PlayStation 3 game's title ID is read from it.
    /// </summary>
    public async Task<ContentChanges?> CheckContentAsync(EmulatorRequirement req, RommRom rom, string romPath, CacheService cache, CancellationToken ct)
    {
        if (!await cache.RefreshFileListAsync(rom, ChangeCheckTimeout, ct)) return null;

        List<ContentChange> items = new(cache.GameChangesOrBaseline(rom));
        if (SupportsDlc(req)) items.AddRange(cache.ExtraChanges(rom, req.Emulator.UpdatesWithDlc));

        Ps3UpdateStatus? ps3 = null;
        if (req.Emulator.Id == "rpcs3" && RomFiles.UpdateFiles(rom).Count > 0)
        {
            try
            {
                ps3 = await CheckPs3UpdatesAsync(req, rom, romPath, ct, includeSony: false);
                items.AddRange(ContentCheck.Ps3Changes(ps3));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                /* the title ID could not be read, or the server did not answer: what was found for the game and its content still counts,
                   and the Game updates menu says what is wrong when it is asked */
            }
        }
        // A game made from its extra content has no game files of its own: a change to any of that content changes the game.
        if (cache.MadeFromExtras(rom)) items = items.Select(i => i with { Group = ContentGroup.Game }).ToList();
        return new ContentChanges(items, ps3);
    }

    // ---------- PlayStation 3 game updates ----------

    private static readonly Lazy<HttpClient> SonyHttp = new(Ps3Updates.CreateHttpClient);

    /// <summary>
    /// Finds the updates a PlayStation 3 game can have, from Sony and from the RomM server (see <see cref="Ps3Updates.Merge"/>),
    /// and compares them with what RPCS3 has installed. The game must be downloaded and ready (see <see cref="PrepareRomAsync"/>)
    /// so that its title ID can be read. If Sony can't be reached the updates the server holds are still offered. With
    /// <paramref name="includeSony"/> false Sony is not asked at all (the start-up check looks at the RomM server only).
    /// </summary>
    public async Task<Ps3UpdateStatus> CheckPs3UpdatesAsync(EmulatorRequirement req, RommRom rom, string romPath, CancellationToken ct, bool includeSony = true)
    {
        string exe = FindExe(req.Emulator) ?? throw new InvalidOperationException($"{req.Emulator.Name} is not installed.");
        LaunchContext ctx = BuildContext(req, exe, romPath, [], rom.Id);
        string titleId = Rpcs3Games.TitleId(ctx.RomPath)
            ?? throw new InvalidOperationException("This game's title ID could not be read, so its updates can't be looked up.");

        List<RommRomFile> onServer = RomFiles.UpdateFiles(rom).Where(f => Ps3Updates.VersionFromFileName(f.FileName) is not null).ToList();
        List<Ps3Patch> fromSony = [];
        if (includeSony)
        {
            try { fromSony = await Ps3Updates.QueryAsync(SonyHttp.Value, titleId, ct); }
            catch (RommApiException) when (onServer.Count > 0) { fromSony = []; }   // the server's copies will do
        }

        List<Ps3Patch> patches = Ps3Updates.Merge(fromSony, onServer);
        return new Ps3UpdateStatus(titleId, Ps3Updates.InstalledVersion(ctx.InstallDir, titleId, Rpcs3Games.AppVersion(ctx.RomPath)), patches);
    }

    /// <summary>What an update run did.</summary>
    /// <param name="FromServer">Updates taken from the RomM server.</param>
    /// <param name="FromSony">Updates taken from Sony.</param>
    /// <param name="Uploaded">Updates from Sony that were then added to the RomM server.</param>
    /// <param name="UploadProblem">Why adding them to the server failed (the updates themselves are installed regardless), or null.</param>
    public sealed record Ps3UpdateResult(int FromServer, int FromSony, int Uploaded, string? UploadProblem);

    /// <summary>
    /// Installs every update the game is missing in RPCS3, oldest first: from the RomM server where it holds the update, else from
    /// Sony. With <paramref name="uploadToServer"/> the ones that came from Sony are then added to the game's update folder on
    /// the server, so they are there next time (and for other computers).
    /// </summary>
    public async Task<Ps3UpdateResult> InstallPs3UpdatesAsync(EmulatorRequirement req, RommRom rom, string romPath, Ps3UpdateStatus status,
        RommApiClient? server, bool uploadToServer, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        IReadOnlyList<Ps3Patch> pending = status.Pending;
        if (pending.Count == 0) throw new InvalidOperationException("There is no update to install.");
        string exe = FindExe(req.Emulator) ?? throw new InvalidOperationException($"{req.Emulator.Name} is not installed.");
        LaunchContext ctx = BuildContext(req, exe, romPath, [], rom.Id);
        string? disc = Rpcs3Games.AppVersion(ctx.RomPath);

        string staging = Path.Combine(paths.Downloads, "ps3-update-" + Guid.NewGuid().ToString("N"));
        try
        {
            List<(Ps3Patch Patch, string File, bool FromSony)> files = new();
            for (int i = 0; i < pending.Count; i++)
            {
                Ps3Patch patch = pending[i];
                string file = Path.Combine(staging, AppPaths.Safe(patch.FileName));
                string label = $"Downloading update {patch.Version} ({i + 1} of {pending.Count})";
                Progress<(long done, long? total)> p = new(x => progress?.Report((label, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));

                bool fromSony = patch.ServerFile is null || server is null;
                if (!fromSony)
                {
                    try
                    {
                        await server!.DownloadAsync(server.RomContentPath(rom.Id, patch.ServerFile!.FileName, [patch.ServerFile.Id]), file, p, ct);
                        // Sony's checksum, when it is known, still has to match: a damaged or altered copy is not installed.
                        if (patch.Sha1.Length > 0 && !await Task.Run(() => Ps3Updates.IsIntact(file, patch.Sha1), ct))
                        {
                            File.Delete(file);
                            throw new RommApiException("the copy on the RomM server doesn't match Sony's checksum");
                        }
                    }
                    catch (RommApiException) when (patch.Url.Length > 0) { fromSony = true; }   // fall back to Sony
                }
                if (fromSony)
                {
                    if (patch.Url.Length == 0) throw new InvalidOperationException($"Update {patch.Version} could not be fetched from the RomM server, and Sony does not list it.");
                    await Ps3Updates.DownloadAsync(SonyHttp.Value, patch, file, p, ct);
                }
                files.Add((patch, file, fromSony));
            }

            for (int i = 0; i < files.Count; i++)
            {
                progress?.Report(($"Installing update {files[i].Patch.Version} ({i + 1} of {files.Count}) in RPCS3", double.NaN));
                await Ps3Updates.InstallAsync(ctx, files[i].File, status.TitleId, files[i].Patch, disc, ct);
            }

            int uploaded = 0;
            string? problem = null;
            if (uploadToServer && server is not null)
            {
                foreach ((Ps3Patch? patch, string? file, bool fromSony) in files.Where(f => f.FromSony))
                {
                    string label = $"Saving update {patch.Version} on your RomM server";
                    Progress<(long done, long? total)> p = new(x => progress?.Report((label, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                    try { await server.UploadRomFileAsync(rom.PlatformId, rom.Id, "update", file, patch.FileName, p, ct); uploaded++; }
                    catch (RommApiException ex) { problem = ex.Message; break; }   // the rest would meet the same refusal
                }
            }
            return new Ps3UpdateResult(files.Count(f => !f.FromSony), files.Count(f => f.FromSony), uploaded, problem);
        }
        finally { try { Directory.Delete(staging, true); } catch { } }
    }

    /// <summary>Runs the emulator's after-start step (if it has one). Never throws: it is a convenience on top of playing.</summary>
    public async Task AfterStartAsync(EmulatorRequirement req, string romPath, int romId, Process process, CancellationToken ct)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.AfterStart is null || FindExe(e) is not { } exe) return;
        try { await e.AfterStart(BuildContext(req, exe, romPath, [], romId), process, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* the game still plays */ }
    }

    /// <summary>Runs the emulator's before-stop step (if it has one) so the frontend can close it afterwards. Never throws.</summary>
    public async Task BeforeStopAsync(EmulatorRequirement req, string romPath, int romId, Process process, CancellationToken ct)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.BeforeStop is null || FindExe(e) is not { } exe) return;
        try { await e.BeforeStop(BuildContext(req, exe, romPath, [], romId), process, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* close it anyway */ }
    }

    /// <summary>For "start fresh": removes this game's save data from the emulator's own folders so it really begins from nothing.</summary>
    public void ClearEmulatorSaves(EmulatorRequirement req, string romPath, int romId)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.ClearSaves is null || FindExe(e) is not { } exe) return;
        try { e.ClearSaves(BuildContext(req, exe, romPath, [], romId)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
    }

    /// <summary>After the game closes: collects the save data it wrote so it can be synced. Never throws; saves are best effort.</summary>
    public void CaptureSaves(EmulatorRequirement req, string romPath, int romId, DateTime started)
    {
        EmulatorDefinition e = req.Emulator;
        if (e.CaptureSaves is null || FindExe(e) is not { } exe) return;
        try { e.CaptureSaves(BuildContext(req, exe, romPath, [], romId), started); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the next launch tries again */ }
    }

    /// <summary>The hidden folder of an install that holds the private XDG folders of an emulator with <see cref="LinuxBuild.DataLinks"/>.</summary>
    private static string XdgRoot(string installDir) => Path.Combine(installDir, ".xdg");

    /// <summary>
    /// The variables that make a Linux emulator keep its settings and data inside its install: its XDG folders and its home
    /// folder are redirected to a private set (see <see cref="PrepareLinuxData"/>), so nothing is written to the player's own
    /// home folder (some emulators, for example, register a Discord launcher entry under the home folder directly).
    /// </summary>
    internal IReadOnlyDictionary<string, string> LinuxEnvironment(EmulatorDefinition e, string installDir)
    {
        if (!Host.IsLinux || e.Linux?.DataLinks is not { Count: > 0 }) return new Dictionary<string, string>();
        string root = XdgRoot(installDir);
        Dictionary<string, string> env = new()
        {
            ["HOME"] = Path.Combine(root, "home"),
            ["XDG_CONFIG_HOME"] = Path.Combine(root, "config"),
            ["XDG_DATA_HOME"] = Path.Combine(root, "data"),
            ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"),
            ["XDG_STATE_HOME"] = Path.Combine(root, "state"),
        };
        // X11 finds its login cookie in ~/.Xauthority unless told where it is; keep it working with the home folder moved.
        string? realHome = System.Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("XAUTHORITY")) && !string.IsNullOrEmpty(realHome)
            && File.Exists(Path.Combine(realHome, ".Xauthority")))
            env["XAUTHORITY"] = Path.Combine(realHome, ".Xauthority");
        return env;
    }

    /// <summary>
    /// Creates the private XDG folders for a Linux emulator and links each of its own folders (for example
    /// "~/.config/PCSX2") to the matching place inside the install, so the settings, saves and BIOS files the rest of the app
    /// handles at fixed places in the install are exactly where the emulator reads and writes them. Safe to repeat.
    /// </summary>
    internal void PrepareLinuxData(EmulatorDefinition e, string installDir)
    {
        if (!Host.IsLinux || e.Linux?.DataLinks is not { Count: > 0 } links) return;
        string root = XdgRoot(installDir);
        foreach (string? name in new[] { "home", "config", "data", "cache", "state" }) Directory.CreateDirectory(Path.Combine(root, name));

        foreach (DataLink link in links)
        {
            string baseDir = Path.Combine(root, link.Base == XdgBase.Config ? "config" : "data");
            string path = Path.Combine(baseDir, link.Name);
            string target = link.Target.Length == 0 ? installDir : Path.Combine(installDir, link.Target);
            Directory.CreateDirectory(target);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            DirectoryInfo existing = new(path);
            if (existing.LinkTarget is not null)
            {
                if (string.Equals(Path.GetFullPath(existing.LinkTarget, Path.GetDirectoryName(path)!), Path.GetFullPath(target), StringComparison.Ordinal)) continue;
                existing.Delete();   // a link to somewhere else: replace it
            }
            else if (existing.Exists)
            {
                continue;            // a real folder is there already; leave the emulator's data alone
            }
            Directory.CreateSymbolicLink(path, target);
        }
    }

    private static string ControlsRecord(string emulatorId, string platformSlug) => $"controls|{emulatorId}|{PlatformCatalog.Canonical(platformSlug)}";

    /// <summary>The command line, folder and environment the emulator is started with.</summary>
    internal ProcessStartInfo BuildStartInfo(EmulatorDefinition e, string exe, LaunchContext ctx)
    {
        // The player's settings (chosen options, then text arguments) go first: several emulators take the game as the last
        // argument (or after "--"), so anything placed after it would be taken for part of the game.
        string args = e.BuildArguments(ctx);
        string chosen = EmulatorOptionPolicy.BuildArguments(settings, e, ctx.Host, ctx.PlatformSlug, ctx.RomId);
        if (e.FitOptions is not null) chosen = e.FitOptions(ctx, chosen);
        if (chosen.Length > 0) args = chosen + " " + args;

        ProcessStartInfo psi = new(exe, args) { WorkingDirectory = ctx.InstallDir, UseShellExecute = false };
        // Emulators that read pads through SDL (RetroArch, RPCS3, Dolphin...) would, for Xbox-style pads, otherwise hear them only
        // while their own window has the keyboard focus (Windows.Gaming.Input is foreground-only), and this app is still in front for a moment.
        psi.Environment["SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS"] = "1";
        foreach ((string? key, string? value) in ctx.ProcessEnvironment) psi.Environment[key] = value;
        if (e.Environment is { } vars)
            foreach ((string? key, string? value) in vars) psi.Environment[key] = value;
        if (e.LaunchEnvironment?.Invoke(ctx) is { } launchVars)
            foreach ((string? key, string? value) in launchVars) psi.Environment[key] = value;
        // RetroArch's Linux package ships its own home folder (menu assets and so on); use it so nothing lands in the player's real home.
        if (Host.IsLinux && e.Linux?.AppImage is not null && PortableHome(ctx.InstallDir) is { } home) psi.Environment["HOME"] = home;
        return psi;
    }

    /// <summary>Configures the emulator and starts the game. The returned process exits when the player quits.</summary>
    public async Task<Process> LaunchAsync(EmulatorRequirement req, string romPath, IReadOnlyList<string> biosFiles, CancellationToken ct, int romId = 0, GamepadInfo? gamepad = null)
    {
        EmulatorDefinition e = req.Emulator;
        string exe = FindExe(e) ?? throw new InvalidOperationException($"{e.Name} is not installed.");
        LaunchContext ctx = BuildContext(req, exe, romPath, biosFiles, romId, gamepad);
        PrepareLinuxData(e, ctx.InstallDir);
        e.Configure?.Invoke(ctx);
        // Remember that the emulator's files now hold changed controls, so putting them all back later is noticed (see ControlsRestore).
        string controlsRecord = ControlsRecord(e.Id, req.PlatformSlug);
        if (ctx.ControlsCustomised) { if (settings.AppliedConfigOptions.TryAdd(controlsRecord, "custom")) settingsChanged?.Invoke(); }
        else if (ctx.ControlsRestore && settings.AppliedConfigOptions.Remove(controlsRecord)) settingsChanged?.Invoke();
        e.RestoreSaves?.Invoke(ctx);
        if (e.Prepare != null) await e.Prepare(ctx, ct);
        // Last, so the player's choices for settings-file options win over anything the steps above wrote.
        if (EmulatorConfigApplier.Apply(settings, e, ctx)) settingsChanged?.Invoke();

        ProcessStartInfo psi = BuildStartInfo(e, exe, ctx);
        psi.RedirectStandardOutput = true;   // read into a short tail so a failure can say why (see EmulatorExit)
        psi.RedirectStandardError = true;
        Process process = Process.Start(psi) ?? throw new InvalidOperationException($"Failed to start {e.Name}.");
        OutputTail.Attach(process);
        return process;
    }
}
