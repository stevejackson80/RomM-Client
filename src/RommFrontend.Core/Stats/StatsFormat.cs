namespace RommFrontend.Core.Stats;

/// <summary>Turns stats into the short strings shown on screen.</summary>
public static class StatsFormat
{
    /// <summary>"45m", "1h 05m", "12h". Under a minute still reads as played.</summary>
    public static string Duration(long ms)
    {
        if (ms <= 0) return "Not played";
        TimeSpan t = TimeSpan.FromMilliseconds(ms);
        if (t.TotalMinutes < 1) return "<1m";
        if (t.TotalHours < 1) return $"{(int)t.TotalMinutes}m";
        if (t.TotalHours < 10) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
        return $"{(int)t.TotalHours}h";
    }

    /// <summary>"Today", "Yesterday", "3 days ago", "2 weeks ago", or a date for anything older.</summary>
    public static string Ago(DateTimeOffset? when, DateTimeOffset now)
    {
        if (when is not { } w) return "Never";
        int days = (now.ToLocalTime().Date - w.ToLocalTime().Date).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 14 => $"{days} days ago",
            < 60 => $"{days / 7} weeks ago",
            _ => w.ToLocalTime().ToString("d MMM yyyy"),
        };
    }

    public static string Rating(int rating) => rating <= 0 ? "Unrated" : $"{rating}/10";
}
