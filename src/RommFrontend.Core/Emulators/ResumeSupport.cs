using RommFrontend.Core.Storage;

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

/// <summary>What the player chose for a game or a platform: leave it to the next level up, switch it on, or switch it off.</summary>
public enum ResumeChoice { Default, On, Off }

/// <summary>Where the answer to "is resume on?" came from.</summary>
public enum ResumeSource { Unavailable, Game, Platform, Default }

/// <summary>The outcome for one game.</summary>
/// <param name="Available">Whether this emulator and system can do it at all.</param>
/// <param name="Enabled">Whether it will be used (never true when it isn't available).</param>
/// <param name="Source">Which level decided it.</param>
/// <param name="Note">What it does, or why it isn't available.</param>
public sealed record ResumeStatus(bool Available, bool Enabled, ResumeSource Source, string Note);

public static class ResumePolicy
{
    /// <summary>
    /// A game's own choice wins, then its platform's, and otherwise resume is on whenever it is available. Where it isn't
    /// available it is off, whatever was chosen earlier.
    /// </summary>
    public static ResumeStatus Resolve(AppSettings settings, EmulatorDefinition? emulator, EmulatorHost host, string platformSlug, int romId)
    {
        if (emulator is null) return new(false, false, ResumeSource.Unavailable, "There is no emulator for this system yet.");

        ResumeSupport support = emulator.ResumeOn(host);
        if (!support.Available) return new(false, false, ResumeSource.Unavailable, support.Note);

        ResumeChoice game = settings.ResumeForGame(romId);
        if (game != ResumeChoice.Default) return new(true, game == ResumeChoice.On, ResumeSource.Game, support.Note);

        ResumeChoice platform = settings.ResumeForPlatform(platformSlug);
        if (platform != ResumeChoice.Default) return new(true, platform == ResumeChoice.On, ResumeSource.Platform, support.Note);

        return new(true, true, ResumeSource.Default, support.Note);
    }
}
