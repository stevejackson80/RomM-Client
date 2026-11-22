using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>Decides whether a game resumes where it was left: its own choice, else its platform's, else on when the emulator can.</summary>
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
