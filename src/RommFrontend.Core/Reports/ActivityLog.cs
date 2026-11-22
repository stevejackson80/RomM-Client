namespace RommFrontend.Core.Reports;

/// <summary>
/// A short memory of what the app has been doing (a game started, a sync failed, an emulator closed with a code). It is kept in
/// memory only, never written to disk, and is sent nowhere unless the player chooses to attach it to a problem report, after
/// seeing it. It is what makes a report useful when the app has no log file.
/// </summary>
public sealed class ActivityLog(TimeProvider? clock = null, int capacity = 200)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Queue<string> _lines = new();
    private readonly object _lock = new();

    /// <summary>Notes something that happened. Only the first line of the text is kept, and it is cut short.</summary>
    public void Add(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string line = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        if (line.Length > 300) line = line[..300] + "…";
        string stamped = $"{_clock.GetUtcNow():HH:mm:ss} {line}";
        lock (_lock)
        {
            _lines.Enqueue(stamped);
            while (_lines.Count > capacity) _lines.Dequeue();
        }
    }

    /// <summary>The most recent lines, oldest first.</summary>
    public IReadOnlyList<string> Recent(int count = 60)
    {
        lock (_lock) return _lines.Skip(Math.Max(0, _lines.Count - count)).ToList();
    }
}
