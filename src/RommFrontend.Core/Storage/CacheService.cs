using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Compressors.Xz;
using SharpCompress.Readers;

namespace RommFrontend.Core.Storage;

/// <summary>Local cache of ROMs, BIOS/firmware and cover art. Cache hits never touch the network.</summary>
public sealed class CacheService(AppPaths paths, Func<RommApiClient?> clientFactory)
{
    private const string CompleteMarker = ".complete";
    private const string LaunchMarker = ".launch";
    private const string GameNoteFile = ".gamefiles";
    private const string IgnoredFile = ".ignored";
    private static readonly string[] NotAGameExtensions = [".pdf", ".txt", ".nfo", ".jpg", ".jpeg", ".png", ".md", ".html", ".htm", ".xml"];
    private static readonly string[] LaunchPreference = [".m3u", ".cue", ".gdi", ".chd", ".iso", ".cso", ".rvz", ".gcm", ".wbfs", ".nsp", ".xci"];
    private static readonly TimeSpan UnreachableMemory = TimeSpan.FromMinutes(5);
    private DateTime _unreachableAtUtc = DateTime.MinValue;

    /// <summary>Downloads that are running, or finished and not yet taken off, by what is being fetched. Only touched under its own lock.</summary>
    internal Dictionary<string, Task<string>> InFlight { get; } = new();

    private RommApiClient Client => clientFactory() ?? throw new RommApiException("Not connected to a RomM server.");

    // ---------- ROMs ----------

    public string RomDirectory(RommRom rom) =>
        Path.Combine(paths.Roms, AppPaths.Safe(rom.PlatformSlug ?? rom.PlatformId.ToString()), rom.Id.ToString());

    /// <summary>
    /// The game folder (see <see cref="RomDirectory"/>) that holds <paramref name="path"/>, a file somewhere inside it, or null when the path
    /// isn't in a game folder under <paramref name="romsRoot"/>. It reads the two folders <see cref="RomDirectory"/> makes (the platform's,
    /// then the game's) without calling it; a test builds the folder with <see cref="RomDirectory"/> and fails if the two drift apart.
    /// Both paths are turned into their full, long form first: on Windows Path.GetFullPath also expands a short 8.3 path (one with "~"
    /// in it, which AsciiLaunchPath may hand over for a path with an accented letter, every long folder name shortened), so it is
    /// found under the cache's folder as written.
    /// </summary>
    internal static string? RomDirectoryOf(string path, string romsRoot)
    {
        romsRoot = Path.GetFullPath(romsRoot);
        string relative = Path.GetRelativePath(romsRoot, Path.GetFullPath(path));
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return null;
        string[] parts = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3 ? Path.Combine(romsRoot, parts[0], parts[1]) : null;   // <platform>/<game>/<a file or folder in it>
    }

    public bool IsRomCached(RommRom rom) => File.Exists(Path.Combine(RomDirectory(rom), CompleteMarker));

    /// <summary>Returns the path to pass to the emulator, downloading first if not cached.</summary>
    public Task<string> EnsureRomAsync(RommRom rom, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        lock (InFlight)
        {
            string key = "rom:" + rom.Id;
            // Only a download that is still running is shared. A finished one stays listed until the step below has run, and handing that
            // out would download nothing: ReplaceRomAsync then found no new copy, and a failed or cancelled try would be repeated as is.
            if (InFlight.TryGetValue(key, out Task<string>? running) && !running.IsCompleted) return running;
            Task<string> task = EnsureRomCoreAsync(rom, progress, ct);
            InFlight[key] = task;
            task.ContinueWith(_ => Forget(key, task), TaskScheduler.Default);
            return task;
        }
    }

    /// <summary>Takes a finished download off the list, unless a newer one has taken its place there.</summary>
    internal void Forget(string key, Task<string> task)
    {
        lock (InFlight)
        {
            if (InFlight.TryGetValue(key, out Task<string>? listed) && listed == task) InFlight.Remove(key);
        }
    }

    private async Task<string> EnsureRomCoreAsync(RommRom rom, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        string dir = RomDirectory(rom);
        if (!IsRomCached(rom))
        {
            // The list endpoint omits per-file details. For games that live in a folder (maybe with a soundtrack
            // or manual beside them) we need them to download just the game, not the whole folder as one blob.
            // A game can sit wholly under the folder's dlc subfolder (an Xbox 360 arcade game), which makes the server report no files and no
            // folder flags at all (the library's list can show a game with no files for the same reason). The later check for changes compares
            // against the files as the details give them, and the list can give them differently, so the details are asked for always and the
            // note of the files is made only from them.
            bool detailed = false;
            progress?.Report(($"Checking {rom.Title}", double.NaN));
            try
            {
                rom.Files = (await Client.GetRomAsync(rom.Id, ct)).Files;
                detailed = true;
            }
            catch (Exception ex) when (ex is RommApiException or HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                /* fall back to the server's default package below (a timeout is not the player cancelling) */
            }
            if (MadeFromExtras(rom))
                return await EnsureArcadeGameInDlcAsync(rom, dir, detailed, progress, ct);
            DownloadPlan plan = RomFiles.PlanDownload(rom);

            if (Directory.Exists(dir)) Directory.Delete(dir, true); // discard partial leftovers
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, AppPaths.Safe(plan.LocalName));
            Progress<(long done, long? total)> p = new(x =>
                progress?.Report(($"Downloading {rom.Title}", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
            await Client.DownloadAsync(Client.RomContentPath(rom.Id, plan.ContentName, plan.FileIds), target, p, ct);

            if (plan.IsArchive)
            {
                progress?.Report(("Extracting", double.NaN));
                string content = Path.Combine(dir, "content");
                await Task.Run(() => ExtractArchive(target, content, ct), ct);
                File.Delete(target);
            }
            else
            {
                File.WriteAllText(Path.Combine(dir, LaunchMarker), AppPaths.Safe(plan.LocalName)); // exactly what to launch
            }
            File.WriteAllText(Path.Combine(dir, CompleteMarker), DateTimeOffset.UtcNow.ToString("O"));
            if (detailed) WriteGameNote(rom, dir);
        }
        return ResolveLaunchFile(rom, dir);
    }

    private static bool IsXbox360(RommRom rom) =>
        rom.PlatformSlug is { } slug && Emulators.PlatformCatalog.Canonical(slug) == "xbox360";

    /// <summary>
    /// A game whose whole folder is filed as downloadable content (see <see cref="RomFiles.HoldsOnlyDlc"/>): the content is downloaded, as it
    /// would be anyway, and the game is the arcade package among it, taken out of its ZIP. That package is what is launched.
    /// </summary>
    private async Task<string> EnsureArcadeGameInDlcAsync(RommRom rom, string dir, bool detailed, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);   // what is already downloaded is kept: a file of the right size is not fetched again
        await EnsureDlcAsync(rom, progress, ct, includeUpdates: true);
        progress?.Report(("Extracting", double.NaN));
        string? package = await Task.Run(() => Emulators.XeniaArcadePackage.Find(DlcDirectory(rom), Path.Combine(dir, "game"), ct), ct);
        // Nothing is marked complete, so the next start looks again; the files already here are kept, so only this message is repeated.
        if (package is null)
            throw new InvalidDataException($"{rom.Title} has no Xbox Live Arcade game among its files on the server. Check its folder in RomM.");
        File.WriteAllText(Path.Combine(dir, LaunchMarker), Path.GetRelativePath(dir, package));
        File.WriteAllText(Path.Combine(dir, CompleteMarker), DateTimeOffset.UtcNow.ToString("O"));
        if (detailed) WriteGameNote(rom, dir);
        return package;
    }

    // ---------- downloadable content ----------

    /// <summary>Where a game's downloadable content is kept (it goes when the game is removed from the cache).</summary>
    public string DlcDirectory(RommRom rom) => Path.Combine(RomDirectory(rom), "dlc");

    /// <summary>
    /// Downloads the game's downloadable content (and, when asked, its updates) that is not here yet, keeping the folders it was filed in. Nothing is fetched
    /// when it all is. Returns the folder it is in, or null when the game has none.
    /// </summary>
    public async Task<string?> EnsureDlcAsync(RommRom rom, IProgress<(string stage, double fraction)>? progress, CancellationToken ct, bool includeUpdates = false,
        bool fetchMissing = true)
    {
        IReadOnlyList<RommRomFile> files = RomFiles.ExtraFiles(rom, includeUpdates);
        if (files.Count == 0) return null;
        string root = DlcDirectory(rom);
        if (!fetchMissing) return Directory.Exists(root) ? root : null;   // the player chose to leave what is new on the server: use what is here
        for (int i = 0; i < files.Count; i++)
        {
            RommRomFile file = files[i];
            string relative = RomFiles.ExtraRelativePath(file);
            string target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;   // never outside the folder
            if (File.Exists(target) && new FileInfo(target).Length == file.FileSizeBytes) continue;

            string label = files.Count == 1 ? "Downloading extra content" : $"Downloading extra content ({i + 1} of {files.Count})";
            Progress<(long done, long? total)> p = new(x => progress?.Report((label, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
            await Client.DownloadAsync(Client.RomContentPath(rom.Id, file.FileName, [file.Id]), target, p, ct);
        }
        return root;
    }

    // ---------- what has changed on the server ----------

    /// <summary>
    /// Downloads the game again because its files are different on the server. The copy that is here is kept until the new one is in, and
    /// put back if the download fails or is cancelled, so a game that worked still starts. Saved progress is not in the cache and is not touched.
    /// </summary>
    public async Task<string> ReplaceRomAsync(RommRom rom, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string dir = RomDirectory(rom);
        string old = dir + ".old";
        string oldExtra = Path.Combine(old, "dlc");
        bool fromExtras = MadeFromExtras(rom);
        if (Directory.Exists(old)) Directory.Delete(old, true);
        if (Directory.Exists(dir)) Directory.Move(dir, old);
        try
        {
            // The extra content (dlc and updates) is not part of the game's own files: what was downloaded is kept, so a changed game file
            // does not fetch gigabytes of it again. A game that is made from its extra content is put back first, so that only what is
            // different is fetched; any other game's download clears its folder, so the content is put back after it.
            if (fromExtras && Directory.Exists(oldExtra))
            {
                Directory.CreateDirectory(dir);
                Directory.Move(oldExtra, DlcDirectory(rom));
            }
            string path = await EnsureRomAsync(rom, progress, ct);
            if (!fromExtras && Directory.Exists(oldExtra) && !Directory.Exists(DlcDirectory(rom))) Directory.Move(oldExtra, DlcDirectory(rom));
            if (Directory.Exists(old)) Directory.Delete(old, true);
            return path;
        }
        catch
        {
            if (fromExtras && Directory.Exists(DlcDirectory(rom)) && Directory.Exists(old) && !Directory.Exists(oldExtra)) Directory.Move(DlcDirectory(rom), oldExtra);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            if (Directory.Exists(old)) Directory.Move(old, dir);
            throw;
        }
    }

    /// <summary>
    /// True for a game that has no game file of its own on the server because it is filed wholly under its extra content (an Xbox 360 arcade
    /// game): its game is among that content, so a change to any of it is a change to the game.
    /// </summary>
    public bool MadeFromExtras(RommRom rom) => RomFiles.HoldsOnlyDlc(rom) && IsXbox360(rom);

    private void WriteGameNote(RommRom rom, string dir)
    {
        if (rom.Files.Count > 0) File.WriteAllText(Path.Combine(dir, GameNoteFile), ContentCheck.GameNote(rom));
    }

    /// <summary>
    /// Asks the server for the game's current file list (the library's list leaves it out) and puts it in <paramref name="rom"/>. Gives up after
    /// <paramref name="timeout"/> so a slow or unreachable server never holds up starting a game. Returns false when it could not be had.
    /// </summary>
    public async Task<bool> RefreshFileListAsync(RommRom rom, TimeSpan timeout, CancellationToken ct, DateTime? nowUtc = null)
    {
        DateTime now = nowUtc ?? DateTime.UtcNow;
        // The server was out of reach a moment ago: playing from the cache offline must not wait for it again at every start.
        if (now - _unreachableAtUtc < UnreachableMemory) return false;
        using (CancellationTokenSource cap = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            cap.CancelAfter(timeout);
            try
            {
                rom.Files = (await Client.GetRomAsync(rom.Id, cap.Token)).Files;
                return true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && (ex is RommApiException or HttpRequestException or OperationCanceledException))
            {
                // Out of reach (no connection, or too slow) is remembered; an answer with an error code (a game it does not have) is not.
                if (ex is not RommApiException { StatusCode: not null }) _unreachableAtUtc = now;
                return false;
            }
        }
    }

    /// <summary>
    /// The game files that are new or different on the server since the game was downloaded (see <see cref="ContentCheck.GameChanges"/>).
    /// A game downloaded before changes were noted has nothing to compare with, so what the server lists now becomes the baseline (a change
    /// made on the server before the first check is accepted as that baseline and not reported).
    /// </summary>
    public IReadOnlyList<ContentChange> GameChangesOrBaseline(RommRom rom)
    {
        if (!IsRomCached(rom) || rom.Files.Count == 0) return [];
        string note = Path.Combine(RomDirectory(rom), GameNoteFile);
        if (!File.Exists(note)) { WriteGameNote(rom, RomDirectory(rom)); return []; }
        return ContentCheck.GameChanges(rom, File.ReadAllText(note));
    }

    /// <summary>The extra files (downloadable content, and updates when asked) that are new or different on the server since they were downloaded.</summary>
    public IReadOnlyList<ContentChange> ExtraChanges(RommRom rom, bool includeUpdates) =>
        ContentCheck.ExtraChanges(RomFiles.ExtraFiles(rom, includeUpdates), DlcDirectory(rom));

    /// <summary>What the player chose to leave alone last time (see <see cref="ContentChanges.Key"/>), or null.</summary>
    public string? IgnoredChanges(RommRom rom)
    {
        string file = Path.Combine(RomDirectory(rom), IgnoredFile);
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    /// <summary>Remembers that the player chose to leave these changes alone, so they are not asked about again until the server changes further.</summary>
    public void IgnoreChanges(RommRom rom, string key)
    {
        if (Directory.Exists(RomDirectory(rom))) File.WriteAllText(Path.Combine(RomDirectory(rom), IgnoredFile), key);
    }

    // ---------- soundtrack / audio ----------

    public string AudioDirectory(RommRom rom) => Path.Combine(paths.Audio, rom.Id.ToString());

    public string AudioPath(RommRom rom, RommRomFile track) => Path.Combine(AudioDirectory(rom), AppPaths.Safe(track.FileName));

    public bool IsAudioCached(RommRom rom, RommRomFile track) =>
        File.Exists(AudioPath(rom, track)) && !File.Exists(AudioPath(rom, track) + ".part");

    /// <summary>Downloads a soundtrack track into the cache (used when streaming is not possible). Returns its path.</summary>
    public async Task<string> EnsureAudioAsync(RommRom rom, RommRomFile track, IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        string path = AudioPath(rom, track);
        if (IsAudioCached(rom, track)) return path;
        await Client.DownloadAsync(Client.RomContentPath(rom.Id, track.FileName, [track.Id]), path, progress, ct);
        return path;
    }

    private static bool IsXz(string path)
    {
        using (FileStream f = File.OpenRead(path))
        {
            Span<byte> magic = stackalloc byte[6];
            return f.Read(magic) == 6 && magic.SequenceEqual(new byte[] { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 });
        }
    }

    /// <summary>Server path to stream one track from (the proxy adds authentication and forwards range requests).</summary>
    public string AudioServerPath(RommRom rom, RommRomFile track) => Client.RomContentPath(rom.Id, track.FileName, [track.Id]);

    public static string ResolveLaunchFile(RommRom rom, string dir)
    {
        // A single downloaded file records its own name (it may differ from the folder-style FsName).
        string marker = Path.Combine(dir, LaunchMarker);
        if (File.Exists(marker))
        {
            string name = File.ReadAllText(marker).Trim();
            if (name.Length > 0) return Path.Combine(dir, name);
        }

        string content = Path.Combine(dir, "content");
        if (!Directory.Exists(content))
            return Path.Combine(dir, AppPaths.Safe(rom.FsName));

        List<string> files = Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories).ToList();
        foreach (string ext in LaunchPreference)
        {
            string? hit = files.Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                           .OrderBy(f => f.Length).FirstOrDefault();
            if (hit != null) return ext == ".m3u" ? SingleDisc(hit) ?? hit : hit;
        }
        // No recognised disc image: take the biggest file that is plausibly the game. Extras that ride along in a
        // folder download (a soundtrack, a manual) are bigger than a cartridge ROM, so they must not win.
        List<string> candidates = files.Where(f => !RomFiles.IsAudio(f) && !NotAGameExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
        return (candidates.Count > 0 ? candidates : files).OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() ?? content;
    }

    /// <summary>
    /// The disc a playlist names, when it names just one: a playlist of one disc adds nothing, and some cores cannot open one (Beetle PCE
    /// stops at once with "Error opening CD" on a one-line .m3u that its own .cue opens without trouble; Opera cannot open a playlist at all).
    /// RomM adds such a playlist itself to the zip of any multi-file game, so a game stored as a .cue and .bin files arrives with one. That
    /// playlist can list every file of the disc, not only the disc (a .cue and the .iso or .bin files it points to), so a file that a listed
    /// .cue points to, or that shares a .cue's name, is the same disc and does not count. Null for a playlist of several discs, or one whose
    /// files are not all there, which are launched as they are.
    /// </summary>
    internal static string? SingleDisc(string playlist)
    {
        try
        {
            List<string> entries = File.ReadAllLines(playlist).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
            if (entries.Count == 0) return null;
            string folder = Path.GetFullPath(Path.GetDirectoryName(playlist)!) + Path.DirectorySeparatorChar;
            List<string> files = new();
            foreach (string entry in entries)
            {
                string file = Path.GetFullPath(Path.Combine(folder, entry.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
                if (!file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) return null;   // never a file outside the game's folder
                files.Add(file);
            }

            // What the listed .cue sheets point to, and the names they carry, belong to those discs.
            List<string> cues = files.Where(f => f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)).ToList();
            HashSet<string> tracks = new(StringComparer.OrdinalIgnoreCase);
            foreach (string cue in cues)
                foreach (string line in File.ReadLines(cue))
                    if (CueFile.Match(line) is { Success: true } m)
                        tracks.Add(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cue)!, m.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar))));
            HashSet<string> cueNames = cues.Select(c => Path.Combine(Path.GetDirectoryName(c)!, Path.GetFileNameWithoutExtension(c))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            List<string> discs = files.Where(f => f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)
                || (!tracks.Contains(f) && !cueNames.Contains(Path.Combine(Path.GetDirectoryName(f)!, Path.GetFileNameWithoutExtension(f))))).Distinct().ToList();
            return discs.Count == 1 ? discs[0] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static readonly System.Text.RegularExpressions.Regex CueFile = new("^\\s*FILE\\s+\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    /// <summary>Unpacks an archive. With <paramref name="include"/> only the entries it accepts (by their path in the archive) are written.</summary>
    public static void ExtractArchive(string archive, string destination, CancellationToken ct = default, Func<string, bool>? include = null)
    {
        Directory.CreateDirectory(destination);
        // A .tar.xz is a tar wrapped in XZ, which the archive reader can't open directly: unwrap it first.
        if (IsXz(archive))
        {
            string tar = archive + ".tar";
            try
            {
                using (XZStream xz = new(File.OpenRead(archive)))
                {
                    using (FileStream output = File.Create(tar))
                    {
                            xz.CopyTo(output);
                    }
                }
                ExtractArchive(tar, destination, ct, include);
            }
            finally { try { File.Delete(tar); } catch { } }
            return;
        }
        using (IArchive a = ArchiveFactory.OpenArchive(archive))
        {
            string root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

            string Target(string key)
            {
                // Zip-slip guard: never write outside the destination.
                string outPath = Path.GetFullPath(Path.Combine(destination, key.Replace('/', Path.DirectorySeparatorChar)));
                if (!outPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Archive entry escapes target directory: {key}");
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                return outPath;
            }

            ExtractionOptions options = new() { Overwrite = true };
            if (a.IsSolid)
            {
                // Solid archives (most .7z) must be decoded sequentially; extracting entries one by one
                // re-decodes the stream from the start each time, which is quadratic and effectively hangs.
                using (IReader reader = a.ExtractAllEntries())
                {
                    while (reader.MoveToNextEntry())
                    {
                        ct.ThrowIfCancellationRequested();
                        if (reader.Entry.IsDirectory || (include is not null && !include(reader.Entry.Key!))) continue;
                        reader.WriteEntryToFile(Target(reader.Entry.Key!), options);
                    }
                }
            }
            else
            {
                foreach (IArchiveEntry? entry in a.Entries.Where(e => !e.IsDirectory && (include is null || include(e.Key!))))
                {
                    ct.ThrowIfCancellationRequested();
                    entry.WriteToFile(Target(entry.Key!), options);
                }
            }
        }
    }

    /// <summary>
    /// Reads an archive's files in order and offers each to <paramref name="handle"/> (its path in the archive, and a way to open its bytes: call it
    /// before moving on). A solid archive is decoded once, front to back, whatever is asked of it. <paramref name="progress"/> gets the share of
    /// the files passed so far. Stops early when <paramref name="handle"/> returns false.
    /// </summary>
    public static void ForEachFile(string archive, CancellationToken ct, Func<string, Func<Stream>, bool> handle, Action<double>? progress = null)
    {
        using (IArchive a = ArchiveFactory.OpenArchive(archive))
        {
            int total = Math.Max(1, a.Entries.Count(e => !e.IsDirectory));
            int seen = 0;
            if (a.IsSolid)
            {
                using (IReader reader = a.ExtractAllEntries())
                {
                    while (reader.MoveToNextEntry())
                    {
                        ct.ThrowIfCancellationRequested();
                        if (reader.Entry.IsDirectory) continue;
                        bool go = handle(reader.Entry.Key!, () => reader.OpenEntryStream());
                        progress?.Invoke(Math.Min(1.0, ++seen / (double)total));
                        if (!go) return;
                    }
                }
            }
            else
            {
                foreach (IArchiveEntry? entry in a.Entries.Where(e => !e.IsDirectory))
                {
                    ct.ThrowIfCancellationRequested();
                    bool go = handle(entry.Key!, () => entry.OpenEntryStream());
                    progress?.Invoke(Math.Min(1.0, ++seen / (double)total));
                    if (!go) return;
                }
            }
        }
    }

    // ---------- BIOS / firmware ----------

    public string BiosDirectory(string platformSlug) => Path.Combine(paths.Bios, AppPaths.Safe(platformSlug));

    /// <summary>Downloads every firmware file the server has for the platform that is not yet cached.</summary>
    public async Task<IReadOnlyList<string>> EnsureFirmwareAsync(RommPlatform platform,
        IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string dir = BiosDirectory(platform.Slug);
        Directory.CreateDirectory(dir);
        List<RommFirmware> firmware = platform.Firmware;
        if (firmware.Count == 0)
        {
            try { firmware = await Client.GetFirmwareAsync(platform.Id, ct); }
            catch (RommApiException) { firmware = new(); }
        }
        List<string> result = new();
        foreach (RommFirmware fw in firmware)
        {
            string dest = Path.Combine(dir, AppPaths.Safe(fw.FileName));
            if (!File.Exists(dest) || (fw.FileSizeBytes > 0 && new FileInfo(dest).Length != fw.FileSizeBytes))
            {
                Progress<(long done, long? total)> p = new(x =>
                    progress?.Report(($"Downloading BIOS {fw.FileName}", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                await Client.DownloadAsync(Client.FirmwareContentPath(fw), dest, p, ct);
            }
            result.Add(dest);
        }
        return result;
    }

    // ---------- Covers ----------

    public async Task<string?> GetCoverAsync(RommRom rom, CancellationToken ct = default)
    {
        string? src = rom.PathCoverSmall ?? rom.UrlCover;
        if (string.IsNullOrEmpty(src)) return null;
        string ext = Path.GetExtension(src.Split('?')[0]);
        string file = Path.Combine(paths.Covers, $"{rom.Id}{(ext.Length is > 0 and <= 5 ? ext : ".jpg")}");
        if (File.Exists(file)) return file;
        try
        {
            await Client.DownloadAsync(Client.ResolveAsset(src), file, null, ct);
            return file;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
    }

    /// <summary>Platform logo served by RomM at /assets/platforms/{slug}.ico. Null if unavailable.</summary>
    public async Task<string?> GetPlatformIconAsync(RommPlatform platform, CancellationToken ct = default)
    {
        string file = Path.Combine(paths.Covers, $"platform-{AppPaths.Safe(platform.Slug.ToLowerInvariant())}.ico");
        if (File.Exists(file)) return file;
        foreach (string? slug in new[] { platform.Slug, platform.Slug.ToLowerInvariant(), platform.FsSlug }.Where(s => !string.IsNullOrEmpty(s)).Distinct())
        {
            try
            {
                await Client.DownloadAsync($"/assets/platforms/{Uri.EscapeDataString(slug!)}.ico", file, null, ct);
                return file;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { }
        }
        return null;
    }

    // ---------- Housekeeping ----------

    public long GetCacheSizeBytes() =>
        Directory.Exists(Path.GetDirectoryName(paths.Roms)!)
            ? Directory.EnumerateFiles(Path.GetDirectoryName(paths.Roms)!, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length)
            : 0;

    public void RemoveRom(RommRom rom)
    {
        string d = RomDirectory(rom);
        if (Directory.Exists(d)) Directory.Delete(d, true);
    }

    /// <summary>
    /// Deletes the downloaded copy of every game the server no longer lists (it was deleted from RomM). Saved progress is not
    /// touched. Does nothing for an empty list, so a server that answers badly can never wipe the whole cache.
    /// Returns how many games were removed.
    /// </summary>
    public int RemoveGamesNotIn(IReadOnlyCollection<int> serverIds)
    {
        if (serverIds.Count == 0 || !Directory.Exists(paths.Roms)) return 0;
        HashSet<int> known = serverIds.ToHashSet();
        int removed = 0;
        foreach (string platform in Directory.EnumerateDirectories(paths.Roms))
            foreach (string game in Directory.EnumerateDirectories(platform))
            {
                if (!int.TryParse(Path.GetFileName(game), out int id) || known.Contains(id)) continue;
                try { Directory.Delete(game, true); removed++; } catch (IOException) { /* in use: tried again on the next sync */ }
            }
        return removed;
    }
}
