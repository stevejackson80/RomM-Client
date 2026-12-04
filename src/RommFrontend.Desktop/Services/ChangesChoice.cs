namespace RommFrontend.Desktop.Services;

/// <summary>What the player answered when asked about new or different files on the server before a game starts.</summary>
internal enum ChangesChoice
{
    /// <summary>Fetch them, then start the game.</summary>
    Download,

    /// <summary>Start the game as it is, and do not ask again until the server changes further.</summary>
    Ignore,

    /// <summary>Do not start the game.</summary>
    Cancel,
}
