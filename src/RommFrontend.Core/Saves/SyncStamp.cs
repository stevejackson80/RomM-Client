namespace RommFrontend.Core.Saves;

/// <summary>
/// A short description of the server's copy that changes when the copy does. The server reports the same time with more digits
/// right after an upload than when listing it later, so times are compared to the nearest second, not exactly.
/// </summary>
public static class SyncStamp
{
    public static string FromTime(DateTimeOffset updated, long size) => $"{updated.ToUnixTimeSeconds()}|{size}";

    /// <summary>True when two stamps describe the same server copy (including stamps written by earlier versions, which kept the full time).</summary>
    public static bool Same(string? a, string? b)
    {
        if (a == b) return true;
        if (a is null || b is null) return false;
        return Parse(a) is { } x && Parse(b) is { } y && x.size == y.size && Math.Abs(x.seconds - y.seconds) <= 1;
    }

    private static (long seconds, long size)? Parse(string stamp)
    {
        int bar = stamp.LastIndexOf('|');
        if (bar <= 0 || !long.TryParse(stamp[(bar + 1)..], out long size)) return null;
        string time = stamp[..bar];
        if (long.TryParse(time, out long unix)) return (unix, size);
        return DateTimeOffset.TryParse(time, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset t) ? (t.ToUnixTimeSeconds(), size) : null;
    }
}
