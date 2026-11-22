using RommFrontend.Core.Json;
using System.Text.Json;

namespace RommFrontend.Core.Storage;

/// <summary>Remembers which games were played and when, for the "Continue playing" row.</summary>
public sealed class PlayHistory
{
    private const int MaxEntries = 60;

    /// <summary>When a game was last played and how many times.</summary>
    public sealed record Entry(int RomId, DateTimeOffset LastPlayed, int Count);

    private readonly string _file;
    private readonly object _gate = new();
    private readonly List<Entry> _entries;

    public PlayHistory(string file)
    {
        _file = file;
        _entries = Load();
    }

    /// <summary>Record a launch. A game that is already listed moves to the front.</summary>
    public void Record(int romId, DateTimeOffset? at = null)
    {
        lock (_gate)
        {
            Entry? existing = _entries.FirstOrDefault(e => e.RomId == romId);
            _entries.RemoveAll(e => e.RomId == romId);
            _entries.Insert(0, new Entry(romId, at ?? DateTimeOffset.UtcNow, (existing?.Count ?? 0) + 1));
            if (_entries.Count > MaxEntries) _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
            Save();
        }
    }

    /// <summary>Most recently played first, at most <paramref name="max"/>.</summary>
    public IReadOnlyList<Entry> Recent(int max)
    {
        lock (_gate) return _entries.OrderByDescending(e => e.LastPlayed).Take(max).ToList();
    }

    public void Forget(int romId)
    {
        lock (_gate) { _entries.RemoveAll(e => e.RomId == romId); Save(); }
    }

    private List<Entry> Load()
    {
        try
        {
            if (File.Exists(_file)) return CoreJson.Deserialize<List<Entry>>(File.ReadAllText(_file)) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException) { /* a bad history file is not worth failing over */ }
        return new();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            string tmp = _file + ".tmp";
            File.WriteAllText(tmp, CoreJson.Serialize(_entries));
            File.Move(tmp, _file, overwrite: true);
        }
        catch (IOException) { /* losing one history write is harmless */ }
    }
}
