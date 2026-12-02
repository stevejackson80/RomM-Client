using RommFrontend.Core.Emulators;

namespace RommFrontend.Core.Library;

/// <summary>What is new or different on the server for a game that was downloaded earlier, as the start-up check found it.</summary>
/// <param name="Items">The files, game files first.</param>
/// <param name="Ps3">For a PlayStation 3 game: the updates on the server that RPCS3 does not have yet (null for any other game).</param>
public sealed record ContentChanges(IReadOnlyList<ContentChange> Items, Ps3UpdateStatus? Ps3 = null)
{
    /// <summary>True when nothing is new or different.</summary>
    public bool IsEmpty => Items.Count == 0;

    /// <summary>True when the game's own files are different, so the downloaded copy has to be replaced.</summary>
    public bool GameChanged => Items.Any(i => i.Group == ContentGroup.Game);

    /// <summary>The size of everything that would be fetched.</summary>
    public long Bytes => Items.Sum(i => i.Bytes);

    /// <summary>
    /// Says exactly which files these are, so "ignore" can be remembered for them and the player is asked again only when the
    /// server changes further.
    /// </summary>
    public string Key => string.Join('\n', Items.Select(i => $"{i.Group}|{i.Name}|{i.Bytes}").Order(StringComparer.Ordinal));
}
