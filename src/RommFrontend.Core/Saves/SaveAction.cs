namespace RommFrontend.Core.Saves;

/// <summary>What a save sync should do for one save after comparing this computer, the server and the last sync.</summary>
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
