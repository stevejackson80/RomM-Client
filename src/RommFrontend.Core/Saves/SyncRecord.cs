namespace RommFrontend.Core.Saves;

/// <summary>What was in step the last time this computer synced the item.</summary>
public sealed class SyncRecord
{
    public string LocalHash { get; set; } = "";
    public string ServerStamp { get; set; } = "";
    public int ServerId { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
}
