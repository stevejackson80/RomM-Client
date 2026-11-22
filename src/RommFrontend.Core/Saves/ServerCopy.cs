namespace RommFrontend.Core.Saves;

/// <summary>What the server holds for one item, in the form the sync logic needs.</summary>
public sealed record ServerCopy(int Id, string Stamp, string? ContentHash, DateTimeOffset UpdatedAt, long Size, string? FromDevice, string? Emulator = null, string? FileName = null);
