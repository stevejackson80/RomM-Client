using RommFrontend.Core.Json;
using System.Text.Json;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;

namespace RommFrontend.Core.Storage;

/// <summary>Syncs platforms/games from the server into a local snapshot used for offline browsing.</summary>
public sealed class LibraryService(AppPaths paths)
{
    /// <summary>Told about something a sync could not read but carried on without (the app notes it in its activity log).</summary>
    public Action<string>? Notes { get; set; }

    public LibrarySnapshot? Current { get; private set; }

    public LibrarySnapshot? LoadCached()
    {
        try
        {
            if (File.Exists(paths.LibraryFile))
                Current = CoreJson.Deserialize<LibrarySnapshot>(File.ReadAllText(paths.LibraryFile));
        }
        catch (JsonException) { }
        return Current;
    }

    public async Task<LibrarySnapshot> SyncAsync(RommApiClient client, IProgress<string>? status, CancellationToken ct)
    {
        status?.Report("Fetching platforms…");
        List<RommPlatform> platforms = await client.GetPlatformsAsync(ct);

        status?.Report("Fetching games…");
        List<RommRom> roms = await client.GetAllRomsAsync(new Progress<(int done, int total)>(p =>
            status?.Report($"Fetching games… {p.done}/{p.total}")), ct);

        Dictionary<int, RommPlatform> bySlug = platforms.ToDictionary(p => p.Id);
        foreach (RommRom r in roms)
            if (r.PlatformSlug is null && bySlug.TryGetValue(r.PlatformId, out RommPlatform? pl)) r.PlatformSlug = pl.Slug;

        await FillFileDetailsAsync(client, roms, status, ct);

        // Hide emulator save files and fold alternate versions of one game into a single entry (as RomM's own page does).
        int rawCount = roms.Count;
        roms = LibraryGrouping.Apply(roms);
        if (rawCount != roms.Count) status?.Report($"Tidied {rawCount - roms.Count} save files and alternate versions.");

        LibrarySnapshot snap = new()
        {
            SyncedAt = DateTimeOffset.UtcNow,
            ServerUrl = client.BaseUrl,
            Platforms = platforms.Where(p => p.RomCount > 0 || roms.Any(r => r.PlatformId == p.Id))
                                 .OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            Roms = roms,
        };

        // The collections of the library before this sync, for a kind the server will not give this time (see RefreshHomeDataAsync).
        if (Current is { } before && string.Equals(before.ServerUrl, snap.ServerUrl, StringComparison.OrdinalIgnoreCase)) snap.Collections = [.. before.Collections];
        Current = snap;
        await RefreshPlaytimeAsync(client, ct, save: false);
        await RefreshHomeDataAsync(client, ct, save: false);
        await SaveAsync(ct);
        status?.Report($"Synced {platforms.Count} platforms, {roms.Count} games.");
        return snap;
    }

    /// <summary>Re-reads total time played per game from the server's play sessions. Keeps the old totals if the server can't say.</summary>
    public async Task<bool> RefreshPlaytimeAsync(RommApiClient client, CancellationToken ct, bool save = true)
    {
        if (Current is null) return false;
        try
        {
            Current.Playtime = PlaytimeIndex.Build(await client.GetPlaySessionsAsync(ct));
            if (save) await SaveAsync(ct);
            return true;
        }
        catch (RommApiException) { return false; } // an older server, or a token without the stats scope
    }

    /// <summary>
    /// Reads the data the Home and Collections pages show: totals, suggestions and collections. Each part is optional: one the
    /// server can't provide (an older RomM, a missing permission) keeps its previous value rather than failing the sync.
    /// </summary>
    public async Task<bool> RefreshHomeDataAsync(RommApiClient client, CancellationToken ct, bool save = true)
    {
        if (Current is null) return false;
        bool any = false;

        try { Current.Stats = await client.GetStatsAsync(ct); any = true; } catch (RommApiException) { }
        await ReadSaveCountsAsync(client, ct);
        try { Current.Recommendations = await client.GetRecommendationsAsync(24, ct); any = true; } catch (RommApiException) { }

        // Each kind (the player's own, smart, and each automatic kind) is read on its own: one the server will not give (an error, or
        // an answer this app cannot read) keeps what the library had for that kind, and the rest are still taken. (All or nothing lost
        // every collection when a single kind failed, and a new sync starts with none to fall back on.)
        List<RommCollection> previous = Current.Collections;
        List<RommCollection> collections = new();
        bool anyKind = false;
        List<(string Kind, int? Status)> failed = new();
        async Task Add(string kind, Func<Task<List<RommCollection>>> get)
        {
            try
            {
                List<RommCollection> list = await get();
                foreach (RommCollection c in list) c.Kind = kind;
                collections.AddRange(list);
                anyKind = true;
            }
            catch (Exception ex) when (ex is RommApiException or System.Text.Json.JsonException)
            {
                collections.AddRange(previous.Where(c => c.Kind == kind));
                failed.Add((kind, (ex as RommApiException)?.StatusCode is { } status ? (int)status : null));
                Notes?.Invoke($"Could not read the {kind} collections: {ex.Message}");
            }
        }
        await Add(CollectionKind.Mine, () => client.GetCollectionsAsync(ct));
        await Add(CollectionKind.Smart, () => client.GetSmartCollectionsAsync(ct));
        foreach (string type in CollectionKind.Virtual) await Add(type, () => client.GetVirtualCollectionsAsync(type, ct));
        if (anyKind) { Current.Collections = collections; any = true; }
        Current.CollectionsProblem = DescribeCollectionProblem(failed);

        if (any && save) await SaveAsync(ct);
        return any;
    }

    /// <summary>The words for what went wrong reading collections (null when nothing did).</summary>
    internal static string? DescribeCollectionProblem(IReadOnlyList<(string Kind, int? Status)> failed)
    {
        if (failed.Count == 0) return null;
        if (failed.All(f => f.Status == 403))
            return "RomM refused to share collections (403 Forbidden). The account, or the API token it signs in with, may not have the collections.read permission.";
        string kinds = string.Join(", ", failed.Select(f => f.Kind));
        return failed.Count == CollectionKind.All.Count
            ? "RomM would not give any collections (" + string.Join(", ", failed.Select(f => f.Status?.ToString() ?? "no answer").Distinct()) + ")."
            : $"Some collections could not be read ({kinds}).";
    }

    /// <summary>
    /// The server's totals count every user's saves and states. The Home page shows the signed-in user's own, so those two come
    /// from the user's own lists; when they can't be read the counts are left out rather than showing someone else's.
    /// </summary>
    private async Task ReadSaveCountsAsync(RommApiClient client, CancellationToken ct)
    {
        if (Current?.Stats is not { } stats) return;
        try
        {
            stats.Saves = (await client.GetAllSavesAsync(ct)).Count;
            stats.States = (await client.GetAllStatesAsync(ct)).Count;
        }
        catch (RommApiException) { stats.Saves = 0; stats.States = 0; }
    }

    /// <summary>Re-reads just the user's save and state counts (after a game uploaded progress), so the Home page is up to date.</summary>
    public async Task RefreshSaveCountsAsync(RommApiClient client, CancellationToken ct)
    {
        if (Current?.Stats is null) return;
        await ReadSaveCountsAsync(client, ct);
        await SaveAsync(ct);
    }

    /// <summary>Stores the server's answer after you change a game's status, rating etc. so every screen shows it straight away.</summary>
    public async Task ApplyRomUserAsync(int romId, RommRomUser user, CancellationToken ct = default)
    {
        RommRom? rom = Current?.AllRoms.FirstOrDefault(r => r.Id == romId);
        if (rom is null) return;
        rom.RomUser = user;
        await SaveAsync(ct);
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        if (Current is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(paths.LibraryFile)!);
        string tmp = paths.LibraryFile + ".tmp";
        await File.WriteAllTextAsync(tmp, CoreJson.Serialize(Current), ct);
        File.Move(tmp, paths.LibraryFile, overwrite: true);
    }

    /// <summary>
    /// The list endpoint omits per-file details. Games that live in folders, span several files or have a soundtrack
    /// are the only ones where files matter, so fetch just those (a handful of small requests, a few at a time).
    /// </summary>
    private static async Task FillFileDetailsAsync(RommApiClient client, List<RommRom> roms, IProgress<string>? status, CancellationToken ct)
    {
        List<RommRom> needing = roms.Where(RomFiles.NeedsFileDetails).ToList();
        if (needing.Count == 0) return;

        status?.Report($"Reading file lists for {needing.Count} games…");
        await Parallel.ForEachAsync(needing, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (rom, token) =>
        {
            try { rom.Files = (await client.GetRomAsync(rom.Id, token)).Files; }
            catch (RommApiException) { /* keep the list data; the file list is fetched again if the game is played */ }
        });
    }
}
