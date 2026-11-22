namespace RommClient.Web.Services;

/// <summary>Limits how often one visitor can send a message from the website (the API limits the website as a whole as well).</summary>
public sealed class SubmitThrottle(TimeProvider clock)
{
    private readonly Dictionary<string, List<DateTimeOffset>> _sent = new();
    private readonly object _lock = new();

    public const int Allowed = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>True (and counted) if this visitor may send now.</summary>
    public bool Allow(string visitor)
    {
        lock (_lock)
        {
            DateTimeOffset now = clock.GetUtcNow();
            if (_sent.Count > 5_000) _sent.Clear();   // never grows without bound
            if (!_sent.TryGetValue(visitor, out List<DateTimeOffset>? times)) _sent[visitor] = times = [];
            times.RemoveAll(t => now - t > Window);
            if (times.Count >= Allowed) return false;
            times.Add(now);
            return true;
        }
    }
}
