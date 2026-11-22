namespace RommFrontend.Core.Emulators;

/// <summary>
/// Whether the app can keep a "resume point" (a save state: stop in the middle of a game and carry on from the same spot
/// next time) for an emulator on a system. It is available only where the app can really drive the emulator: load a state when
/// the game starts and save one when it is closed. Everything else says why not. A game's own saves (memory cards, battery
/// saves) have nothing to do with this and are always kept and synced.
/// </summary>
/// <param name="Available">True when the app can do it.</param>
/// <param name="Note">What it does (when available), or why it can't be used (when not).</param>
public sealed record ResumeSupport(bool Available, string Note)
{
    public static ResumeSupport Yes(string note) => new(true, note);
    public static ResumeSupport No(string reason) => new(false, reason);
}
