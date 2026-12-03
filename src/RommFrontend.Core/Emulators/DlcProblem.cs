namespace RommFrontend.Core.Emulators;

/// <summary>Something wrong with a piece of downloadable content, which stopped it being installed or unlocked.</summary>
/// <param name="File">The file it came in (as the server names it).</param>
/// <param name="Local">Something on this computer stopped it, so there is nothing to check on the server; the reason says what to do.</param>
/// <param name="Reason">What is wrong, as a phrase that follows the file name ("is for another game: ...").</param>
public sealed record DlcProblem(string File, string Reason, bool Local = false);
