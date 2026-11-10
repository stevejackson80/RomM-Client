using RommFrontend.Core.Api;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace RommFrontend.Core.Storage;

/// <summary>Local cache of ROMs, BIOS/firmware and cover art. Cache hits never touch the network.</summary>
public sealed class CacheService(AppPaths paths, Func<RommApiClient?> clientFactory)
{
    private const string CompleteMarker = ".complete";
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
            if (Directory.Exists(dir)) Directory.Delete(dir, true); // discard partial leftovers
            Directory.CreateDirectory(dir);
            var multi = rom.HasMultipleFiles || rom.Files.Count > 1;
            var target = Path.Combine(dir, multi ? "_download.zip" : AppPaths.Safe(rom.FsName));
            var p = new Progress<(long done, long? total)>(x =>
                progress?.Report(($"Downloading {rom.Title}", x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
            await Client.DownloadAsync(Client.RomContentPath(rom), target, p, ct);

            if (multi)
            {
                progress?.Report(("Extracting", double.NaN));
                var content = Path.Combine(dir, "content");
                await Task.Run(() => ExtractArchive(target, content, ct), ct);
                File.Delete(target);
            }
            File.WriteAllText(Path.Combine(dir, CompleteMarker), DateTimeOffset.UtcNow.ToString("O"));
        }
        return ResolveLaunchFile(rom, dir);
    }

    public static string ResolveLaunchFile(RommRom rom, string dir)
    {
        var content = Path.Combine(dir, "content");
        if (!Directory.Exists(content))
            return Path.Combine(dir, AppPaths.Safe(rom.FsName));

        var files = Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories).ToList();
        foreach (var ext in LaunchPreference)
        {
            var hit = files.Where(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                           .OrderBy(f => f.Length).FirstOrDefault();
            if (hit != null) return hit;
        }
        // Single top-level file/folder inside the archive (e.g. an extracted game directory): fall back to biggest file.
        return files.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() ?? content;
    }

    public static void ExtractArchive(string archive, string destination, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destination);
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
                if (reader.Entry.IsDirectory) continue;
                reader.WriteEntryToFile(Target(reader.Entry.Key!), options);
            }
        }
        else
        {
            foreach (var entry in a.Entries.Where(e => !e.IsDirectory))
            {
                ct.ThrowIfCancellationRequested();
                entry.WriteToFile(Target(entry.Key!), options);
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
}
