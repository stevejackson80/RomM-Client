namespace RommFrontend.Core.Saves;

/// <summary>How one save stands: what this computer has, what the server has, and what to do about it.</summary>
public sealed record SaveStatus(SaveItem Item, LocalCopy? Local, ServerCopy? Server, SaveAction Action);
