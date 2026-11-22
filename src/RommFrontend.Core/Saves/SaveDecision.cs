namespace RommFrontend.Core.Saves;

public enum SaveAction
{
    /// <summary>Both sides agree (or neither has anything).</summary>
    None,
    /// <summary>Only this computer changed since the last sync: send it to the server.</summary>
    Upload,
    /// <summary>Only the server changed (or this computer has nothing): the server's copy is newer.</summary>
    Download,
    /// <summary>Both changed on their own: the player decides.</summary>
    Conflict,
}

/// <summary>Works out what to do with one save by comparing this computer, the server, and the last time they matched.</summary>
public static class SaveDecision
{
    public static SaveAction Decide(LocalCopy? local, ServerCopy? server, SyncRecord? last)
    {
        if (local is null && server is null) return SaveAction.None;
        if (server is null) return SaveAction.Upload;
        if (local is null) return SaveAction.Download;

        // Identical contents need nothing, whatever the history says.
        if (!string.IsNullOrEmpty(server.ContentHash) && string.Equals(server.ContentHash, local.Hash, StringComparison.OrdinalIgnoreCase))
            return SaveAction.None;

        // Never synced before and the two differ: neither is known to be the newer one.
        if (last is null) return SaveAction.Conflict;

        bool localChanged = !string.Equals(last.LocalHash, local.Hash, StringComparison.OrdinalIgnoreCase);
        bool serverChanged = !SyncStamp.Same(last.ServerStamp, server.Stamp);
        return (localChanged, serverChanged) switch
        {
            (false, false) => SaveAction.None,
            (true, false) => SaveAction.Upload,
            (false, true) => SaveAction.Download,
            _ => SaveAction.Conflict,
        };
    }
}
