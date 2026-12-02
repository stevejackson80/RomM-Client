namespace RommFrontend.Core.Emulators;

/// <summary>What putting a game's downloadable content in place did.</summary>
/// <param name="Installed">How many pieces were installed now.</param>
/// <param name="AlreadyThere">How many were already installed from before.</param>
/// <param name="Problems">Pieces that could not be installed, which the player has not been told about before.</param>
public sealed record DlcInstallResult(int Installed, int AlreadyThere, IReadOnlyList<DlcProblem> Problems)
{
    /// <summary>The words to show the player for the problems, or null when there are none.</summary>
    public string? ProblemText()
    {
        if (Problems.Count == 0) return null;
        string text = string.Join("\n\n", Problems.Select(p => $"{p.File} {p.Reason}."));
        int fromServer = Problems.Count(p => !p.Local);
        return fromServer == 0 ? text : text +
            "\n\nThe game starts without " + (fromServer == 1 ? "it" : "them") + ". Check the file on your RomM server (it may be damaged, or kept with the wrong game).";
    }
}
