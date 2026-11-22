using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace RommFrontend.Core.Storage;

/// <summary>Local cache of ROMs, BIOS/firmware and cover art. Cache hits never touch the network.</summary>
public sealed class CacheService(AppPaths paths, Func<RommApiClient?> clientFactory)
{
    private const string CompleteMarker = ".complete";
    private const string LaunchMarker = ".launch";
    private static readonly string[] NotAGameExtensions = [".pdf", ".txt", ".nfo", ".jpg", ".jpeg", ".png", ".md", ".html", ".htm", ".xml"];
    private static readonly string[] LaunchPreference = [".m3u", ".cue", ".gdi", ".chd", ".iso", ".cso", ".rvz", ".gcm", ".wbfs", ".nsp", ".xci"];
    private readonly Dictionary<string, Task<string>> _inFlight = new();

    private RommApiClient Client => clientFactory() ?? throw new RommApiException("Not connected to a RomM server.");

    // ---------- ROMs ----------

    public string RomDirectory(RommRom rom) =>
        Path.Combine(paths.Roms, AppPaths.Safe(rom.PlatformSlug ?? rom.PlatformId.ToString()), rom.Id.ToString());

    public bool IsRomCached(RommRom rom) => File.Exists(Path.Combine(RomDirectory(rom), CompleteMarker));

    /// <summary>Returns the path to pass to the emulator, downloading first if not cached.</summary>
    public Task<string> EnsureRomAsync(RommRom rom, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        lock (_inFlight)
        {
            var key = "rom:" + rom.Id;
            if (_inFlight.TryGetValue(key, out var running)) return running;
            var task = EnsureRomCoreAsync(rom, progress, ct);
            _inFlight[key] = task;
            task.ContinueWith(_ => { lock (_inFlight) _inFlight.Remove(key); }, TaskScheduler.Default);
            return task;
        }
    }

    private async Task<string> EnsureRomCoreAsync(RommRom rom, IProgress<(string, double)>? progress, CancellationToken ct)
    {
        var dir = RomDirectory(rom);
        if (!IsRomCached(rom))
        {
            // The list endpoint omits per-file details. For games that live in a folder (maybe with a soundtrack
            // or manual beside them) we need them to download just the game, not the whole folder as one blob.
            if (RomFiles.NeedsFileDetails(rom))
            {
                progress?.Report(($"Checking {rom.Title}", double.NaN));
                try { rom.Files = (await Client.GetRomAsync(rom.Id, ct)).Files; }
                catch (RommApiException) { /* fall back to the server's default package below */ }
            }
            var plan = RomFiles.PlanDownload(rom);

            if (Directory.Exists(dir)) Directory.Delete(dir, true); // discard partial leftovers
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, AppPaths.Safe(plan.LocalName));
            var p = new Progress<(long done, long? total)>(x =>
                progress?.Report(($"Downloading {rom.Title}", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
            await Client.DownloadAsync(Client.RomContentPath(rom.Id, plan.ContentName, plan.FileIds), target, p, ct);

            if (plan.IsArchive)
            {
                progress?.Report(("Extracting", double.NaN));
                var content = Path.Combine(dir, "content");
                await Task.Run(() => ExtractArchive(target, content, ct), ct);
                File.Delete(target);
            }
            else
            {
                File.WriteAllText(Path.Combine(dir, LaunchMarker), AppPaths.Safe(plan.LocalName)); // exactly what to launch
            }
            File.WriteAllText(Path.Combine(dir, CompleteMarker), DateTimeOffset.UtcNow.ToString("O"));
        }
        return ResolveLaunchFile(rom, dir);
    }

    // ---------- downloadable content ----------

    /// <summary>Where a game's downloadable content is kept (it goes when the game is removed from the cache).</summary>
    public string DlcDirectory(RommRom rom) => Path.Combine(RomDirectory(rom), "dlc");

    /// <summary>
    /// Downloads the game's downloadable content that is not here yet, keeping the folders it was filed in. Nothing is fetched
    /// when it all is. Returns the folder it is in, or null when the game has none.
    /// </summary>
    public async Task<string?> EnsureDlcAsync(RommRom rom, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        var files = RomFiles.DlcFiles(rom);
        if (files.Count == 0) return null;
        var root = DlcDirectory(rom);
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var relative = RomFiles.DlcRelativePath(file);
            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!target.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;   // never outside the folder
            if (File.Exists(target) && new FileInfo(target).Length == file.FileSizeBytes) continue;

            var label = files.Count == 1 ? "Downloading extra content" : $"Downloading extra content ({i + 1} of {files.Count})";
            var p = new Progress<(long done, long? total)>(x => progress?.Report((label, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
            await Client.DownloadAsync(Client.RomContentPath(rom.Id, file.FileName, [file.Id]), target, p, ct);
        }
        return root;
    }

    // ---------- soundtrack / audio ----------

    public string AudioDirectory(RommRom rom) => Path.Combine(paths.Audio, rom.Id.ToString());

    public string AudioPath(RommRom rom, RommRomFile track) => Path.Combine(AudioDirectory(rom), AppPaths.Safe(track.FileName));

    public bool IsAudioCached(RommRom rom, RommRomFile track) =>
        File.Exists(AudioPath(rom, track)) && !File.Exists(AudioPath(rom, track) + ".part");

    /// <summary>Downloads a soundtrack track into the cache (used when streaming is not possible). Returns its path.</summary>
    public async Task<string> EnsureAudioAsync(RommRom rom, RommRomFile track, IProgress<(long done, long? total)>? progress, CancellationToken ct)
    {
        var path = AudioPath(rom, track);
        if (IsAudioCached(rom, track)) return path;
        await Client.DownloadAsync(Client.RomContentPath(rom.Id, track.FileName, [track.Id]), path, progress, ct);
        return path;
    }

    private static bool IsXz(string path)
    {
        using var f = File.OpenRead(path);
        Span<byte> magic = stackalloc byte[6];
        return f.Read(magic) == 6 && magic.SequenceEqual(new byte[] { 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00 });
    }

    /// <summary>Server path to stream one track from (the proxy adds authentication and forwards range requests).</summary>
    public string AudioServerPath(RommRom rom, RommRomFile track) => Client.RomContentPath(rom.Id, track.FileName, [track.Id]);

    public static string ResolveLaunchFile(RommRom rom, string dir)
    {
        // A single downloaded file records its own name (it may differ from the folder-style FsName).
        var marker = Path.Combine(dir, LaunchMarker);
        if (File.Exists(marker))
        {
            var name = File.ReadAllText(marker).Trim();
            if (name.Length > 0) return Path.Combine(dir, name);
        }

        var content = Path.Combine(dir, "content");
        if (!Directory.Exists(content))
            return Path.Combine(dir, AppPaths.Safe(rom.FsName));

        var files = Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories).ToList();
        foreach (var ext in LaunchPreference)
        {
            var hit = files.Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                           .OrderBy(f => f.Length).FirstOrDefault();
            if (hit != null) return ext == ".m3u" ? SingleDisc(hit) ?? hit : hit;
        }
        // No recognised disc image: take the biggest file that is plausibly the game. Extras that ride along in a
        // folder download (a soundtrack, a manual) are bigger than a cartridge ROM, so they must not win.
        var candidates = files.Where(f => !RomFiles.IsAudio(f) && !NotAGameExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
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
            var entries = File.ReadAllLines(playlist).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
            if (entries.Count == 0) return null;
            var folder = Path.GetFullPath(Path.GetDirectoryName(playlist)!) + Path.DirectorySeparatorChar;
            var files = new List<string>();
            foreach (var entry in entries)
            {
                var file = Path.GetFullPath(Path.Combine(folder, entry.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
                if (!file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) return null;   // never a file outside the game's folder
                files.Add(file);
            }

            // What the listed .cue sheets point to, and the names they carry, belong to those discs.
            var cues = files.Where(f => f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)).ToList();
            var tracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cue in cues)
                foreach (var line in File.ReadLines(cue))
                    if (CueFile.Match(line) is { Success: true } m)
                        tracks.Add(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cue)!, m.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar))));
            var cueNames = cues.Select(c => Path.Combine(Path.GetDirectoryName(c)!, Path.GetFileNameWithoutExtension(c))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var discs = files.Where(f => f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)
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
        // A .tar.xz (Xenia's Linux package) is a tar wrapped in XZ, which the archive reader can't open directly: unwrap it first.
        if (IsXz(archive))
        {
            var tar = archive + ".tar";
            try
            {
                using (var xz = new SharpCompress.Compressors.Xz.XZStream(File.OpenRead(archive)))
                using (var output = File.Create(tar))
                    xz.CopyTo(output);
                ExtractArchive(tar, destination, ct, include);
            }
            finally { try { File.Delete(tar); } catch { } }
            return;
        }
        using var a = ArchiveFactory.OpenArchive(archive);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;

        string Target(string key)
        {
            // Zip-slip guard: never write outside the destination.
            var outPath = Path.GetFullPath(Path.Combine(destination, key.Replace('/', Path.DirectorySeparatorChar)));
            if (!outPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Archive entry escapes target directory: {key}");
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            return outPath;
        }

        var options = new ExtractionOptions { Overwrite = true };
        if (a.IsSolid)
        {
            // Solid archives (most .7z) must be decoded sequentially; extracting entries one by one
            // re-decodes the stream from the start each time, which is quadratic and effectively hangs.
            using var reader = a.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory || (include is not null && !include(reader.Entry.Key!))) continue;
                reader.WriteEntryToFile(Target(reader.Entry.Key!), options);
            }
        }
        else
        {
            foreach (var entry in a.Entries.Where(e => !e.IsDirectory && (include is null || include(e.Key!))))
            {
                ct.ThrowIfCancellationRequested();
                entry.WriteToFile(Target(entry.Key!), options);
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
        using var a = ArchiveFactory.OpenArchive(archive);
        var total = Math.Max(1, a.Entries.Count(e => !e.IsDirectory));
        var seen = 0;
        if (a.IsSolid)
        {
            using var reader = a.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                ct.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory) continue;
                var go = handle(reader.Entry.Key!, () => reader.OpenEntryStream());
                progress?.Invoke(Math.Min(1.0, ++seen / (double)total));
                if (!go) return;
            }
        }
        else
        {
            foreach (var entry in a.Entries.Where(e => !e.IsDirectory))
            {
                ct.ThrowIfCancellationRequested();
                var go = handle(entry.Key!, () => entry.OpenEntryStream());
                progress?.Invoke(Math.Min(1.0, ++seen / (double)total));
                if (!go) return;
            }
        }
    }

    // ---------- BIOS / firmware ----------

    public string BiosDirectory(string platformSlug) => Path.Combine(paths.Bios, AppPaths.Safe(platformSlug));

    /// <summary>Downloads every firmware file the server has for the platform that is not yet cached.</summary>
    public async Task<IReadOnlyList<string>> EnsureFirmwareAsync(RommPlatform platform,
        IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        var dir = BiosDirectory(platform.Slug);
        Directory.CreateDirectory(dir);
        var firmware = platform.Firmware;
        if (firmware.Count == 0)
        {
            try { firmware = await Client.GetFirmwareAsync(platform.Id, ct); }
            catch (RommApiException) { firmware = new(); }
        }
        var result = new List<string>();
        foreach (var fw in firmware)
        {
            var dest = Path.Combine(dir, AppPaths.Safe(fw.FileName));
            if (!File.Exists(dest) || (fw.FileSizeBytes > 0 && new FileInfo(dest).Length != fw.FileSizeBytes))
            {
                var p = new Progress<(long done, long? total)>(x =>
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
        var src = rom.PathCoverSmall ?? rom.UrlCover;
        if (string.IsNullOrEmpty(src)) return null;
        var ext = Path.GetExtension(src.Split('?')[0]);
        var file = Path.Combine(paths.Covers, $"{rom.Id}{(ext.Length is > 0 and <= 5 ? ext : ".jpg")}");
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
        var file = Path.Combine(paths.Covers, $"platform-{AppPaths.Safe(platform.Slug.ToLowerInvariant())}.ico");
        if (File.Exists(file)) return file;
        foreach (var slug in new[] { platform.Slug, platform.Slug.ToLowerInvariant(), platform.FsSlug }.Where(s => !string.IsNullOrEmpty(s)).Distinct())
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
        var d = RomDirectory(rom);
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
        var known = serverIds.ToHashSet();
        var removed = 0;
        foreach (var platform in Directory.EnumerateDirectories(paths.Roms))
            foreach (var game in Directory.EnumerateDirectories(platform))
            {
                if (!int.TryParse(Path.GetFileName(game), out var id) || known.Contains(id)) continue;
                try { Directory.Delete(game, true); removed++; } catch (IOException) { /* in use: tried again on the next sync */ }
            }
        return removed;
    }
}
