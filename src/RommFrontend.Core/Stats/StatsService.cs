using System.Text.Json;
using RommFrontend.Core.Api;

namespace RommFrontend.Core.Stats;

/// <summary>
/// Keeps play sessions until the server has them. A session is written to disk the moment a game closes, so playtime
/// is never lost if the server is offline; it is sent on the next chance and the pending time still counts on screen.
/// </summary>
public sealed class StatsService
{
    /// <summary>Anything shorter than this is a mis-click rather than a play session.</summary>
    public static readonly TimeSpan MinSession = TimeSpan.FromSeconds(10);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private readonly string _file;
    private readonly Func<string?> _deviceId;
    private readonly object _gate = new();
    private readonly List<PlaySessionEntry> _pending;

    public StatsService(string outboxFile, Func<string?> deviceId)
    {
        _file = outboxFile;
        _deviceId = deviceId;
        _pending = Load();
    }

    public int PendingCount { get { lock (_gate) return _pending.Count; } }

    /// <summary>Queue a finished session. Returns false when it was too short to count.</summary>
    public bool Record(int romId, DateTime startUtc, DateTime endUtc)
    {
        var length = endUtc - startUtc;
        if (length < MinSession) return false;
        lock (_gate)
        {
            _pending.Add(new PlaySessionEntry
            {
                RomId = romId,
                StartTime = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(endUtc, DateTimeKind.Utc),
                DurationMs = (long)length.TotalMilliseconds,
            });
            Save();
        }
        return true;
    }

    /// <summary>Time played that the server has not been told about yet.</summary>
    public long PendingMs(int romId)
    {
        lock (_gate) return _pending.Where(p => p.RomId == romId).Sum(p => p.DurationMs);
    }

    /// <summary>Total time played: what the server knows plus anything still waiting to be sent.</summary>
    public long TotalMs(LibrarySnapshot? snap, int romId) =>
        (snap is not null && snap.Playtime.TryGetValue(romId, out var s) ? s.TotalMs : 0) + PendingMs(romId);

    /// <summary>Sends everything pending. Returns how many sessions the server now has; failures leave the queue untouched.</summary>
    public async Task<int> FlushAsync(RommApiClient client, CancellationToken ct)
    {
        List<PlaySessionEntry> batch;
        lock (_gate) batch = _pending.ToList();
        if (batch.Count == 0) return 0;

        PlaySessionIngestResponse resp;
        try { resp = await client.IngestPlaySessionsAsync(new PlaySessionIngestPayload { DeviceId = _deviceId(), Sessions = batch }, ct); }
        catch (RommApiException) { return 0; } // offline, or the server refused: try again next time

        // "created", "duplicate" and "skipped" (already there) are both finished with; anything else stays queued.
        var done = resp.Results.Where(r => r.Status is "created" or "skipped" or "duplicate").Select(r => r.Index).ToHashSet();
        if (resp.Results.Count == 0 && resp.CreatedCount + resp.SkippedCount >= batch.Count)
            done = Enumerable.Range(0, batch.Count).ToHashSet();

        lock (_gate)
        {
            foreach (var i in done.Where(i => i >= 0 && i < batch.Count)) _pending.Remove(batch[i]);
            Save();
        }
        return done.Count;
    }

    /// <summary>
    /// Makes sure this computer is in the server's device list under the logged-in user. Returns the device id to keep
    /// (a saved one is checked first, so another user's device or a deleted one is replaced), or null if the server can't say.
    /// </summary>
    public static async Task<string?> EnsureDeviceAsync(RommApiClient client, string? savedId, DeviceRegistration me, CancellationToken ct)
    {
        try
        {
            if (!string.IsNullOrEmpty(savedId) && await client.DeviceExistsAsync(savedId, ct)) return savedId;
            return await client.RegisterDeviceAsync(me, ct);
        }
        catch (RommApiException) { return string.IsNullOrEmpty(savedId) ? null : savedId; } // offline or no permission: keep what we had
    }

    private List<PlaySessionEntry> Load()
    {
        try { if (File.Exists(_file)) return JsonSerializer.Deserialize<List<PlaySessionEntry>>(File.ReadAllText(_file)) ?? new(); }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        return new();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_pending, Json));
            File.Move(tmp, _file, overwrite: true);
        }
        catch (IOException) { }
    }
}
