namespace RommFrontend.Core.Saves;

/// <summary>The result of looking at a game's saves. <see cref="Online"/> is false when the server could not be asked.</summary>
public sealed record SaveCheck(bool Online, IReadOnlyList<SaveStatus> Items)
{
    /// <summary>The saves the player has to decide about before the game starts: a server copy that differs from this computer's.</summary>
    public IReadOnlyList<SaveStatus> NeedingChoice => Items.Where(i => i.Action is SaveAction.Download or SaveAction.Conflict).ToList();
}
