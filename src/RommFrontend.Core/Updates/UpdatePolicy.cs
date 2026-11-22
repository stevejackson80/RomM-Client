using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Updates;

/// <summary>When an update is offered on its own (at start-up); asking for one by hand always shows it.</summary>
public static class UpdatePolicy
{
    /// <summary>How long "remind me later" stays quiet: the next offer comes at a start-up at least this long after.</summary>
    public static readonly TimeSpan RemindDelay = TimeSpan.FromHours(6);

    public static bool ShouldOffer(AppSettings settings, UpdateInfo update, DateTimeOffset now, bool askedByUser)
    {
        if (askedByUser) return true;
        if (string.Equals(settings.IgnoredUpdateVersion, update.Version, StringComparison.OrdinalIgnoreCase)) return false;
        return settings.UpdateRemindAfter is not { } after || now >= after;
    }

    public static void RemindLater(AppSettings settings, DateTimeOffset now) => settings.UpdateRemindAfter = now + RemindDelay;

    public static void Ignore(AppSettings settings, UpdateInfo update) => settings.IgnoredUpdateVersion = update.Version;
}
