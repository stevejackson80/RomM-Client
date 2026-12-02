namespace RommFrontend.Core.Library;

/// <summary>One file the server holds for a game that is new, or different in size, from what this computer has.</summary>
/// <param name="Name">The file's name on the server.</param>
/// <param name="Bytes">Its size on the server.</param>
/// <param name="Group">What kind of file it is.</param>
/// <param name="IsNew">True when this computer has no such file; false when it has one of another size.</param>
public sealed record ContentChange(string Name, long Bytes, ContentGroup Group, bool IsNew);
