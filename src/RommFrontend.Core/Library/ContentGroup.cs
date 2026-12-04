namespace RommFrontend.Core.Library;

/// <summary>What kind of file on the server has changed since a game was downloaded, which is how the player is told about it.</summary>
public enum ContentGroup
{
    /// <summary>The game's own files.</summary>
    Game,

    /// <summary>Updates (a PlayStation 3 update, an Xbox 360 title update).</summary>
    Update,

    /// <summary>Downloadable content and other extra files an emulator can use.</summary>
    Extra,
}
