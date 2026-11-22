namespace RommFrontend.Core.Saves;

/// <summary>What this computer holds for one item.</summary>
public sealed record LocalCopy(string Hash, DateTimeOffset UpdatedAt, long Size);
