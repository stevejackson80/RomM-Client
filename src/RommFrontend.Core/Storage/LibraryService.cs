using System.Text.Json;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Storage;

/// <summary>Syncs platforms/games from the server into a local snapshot used for offline browsing.</summary>
public sealed class LibraryService(AppPaths paths)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public LibrarySnapshot? Current { get; private set; }

    public LibrarySnapshot? LoadCached()
    {
        try
        {
            if (File.Exists(paths.LibraryFile))
                Current = JsonSerializer.Deserialize<LibrarySnapshot>(File.ReadAllText(paths.LibraryFile));
        }
        catch (JsonException) { }
        return Current;
    }

    public async Task<LibrarySnapshot> SyncAsync(RommApiClient client, IProgress<string>? status, CancellationToken ct)
    {
        status?.Report("Fetching platforms…");
        var platforms = await client.GetPlatformsAsync(ct);

        status?.Report("Fetching games…");
        var roms = await client.GetAllRomsAsync(new Progress<(int done, int total)>(p =>
            status?.Report($"Fetching games… {p.done}/{p.total}")), ct);

        var bySlug = platforms.ToDictionary(p => p.Id);
        foreach (var r in roms)
            if (r.PlatformSlug is null && bySlug.TryGetValue(r.PlatformId, out var pl)) r.PlatformSlug = pl.Slug;

        var snap = new LibrarySnapshot
        {
            SyncedAt = DateTimeOffset.UtcNow,
            ServerUrl = client.BaseUrl,
            Platforms = platforms.Where(p => p.RomCount > 0 || roms.Any(r => r.PlatformId == p.Id))
                                 .OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList(),
            Roms = roms,
        };

        Directory.CreateDirectory(Path.GetDirectoryName(paths.LibraryFile)!);
        var tmp = paths.LibraryFile + ".tmp";
        await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(snap, Json), ct);
        File.Move(tmp, paths.LibraryFile, overwrite: true);
        Current = snap;
        status?.Report($"Synced {platforms.Count} platforms, {roms.Count} games.");
        return snap;
    }
}
