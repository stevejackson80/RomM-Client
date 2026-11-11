namespace RommFrontend.Core.Audio;

/// <summary>
/// The rules for "music follows the selected game": it starts for a game with a soundtrack once the selection
/// settles, and stops as soon as you move to a different game.
/// </summary>
public static class SoundtrackAutoplay
{
    /// <summary>How long a game must stay selected before its music starts, so scrolling past games stays silent.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(600);

    /// <summary>Whatever is playing belongs to a game that is no longer the selected one, so stop it.</summary>
    public static bool ShouldStop(bool playerActive, int? playingRomId, int? selectedRomId) =>
        playerActive && playingRomId != selectedRomId;

    /// <summary>
    /// Start the selected game's soundtrack? Not when autoplay is off, the game has none, the player stopped it on
    /// purpose, or it is already playing.
    /// </summary>
    public static bool ShouldStart(bool enabled, bool hasSoundtrack, bool stoppedByUser, bool alreadyPlaying) =>
        enabled && hasSoundtrack && !stoppedByUser && !alreadyPlaying;
}
