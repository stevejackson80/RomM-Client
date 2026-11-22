using System.Text.Json.Serialization;

namespace RommFrontend.Core.Saves;

/// <summary>An in-game save (battery save, memory card) or an emulator save state.</summary>
public enum SaveKind { Save, State }

/// <summary>
/// One piece of save data for one game: where it lives on this computer and how it is filed on the server.
/// For a folder (e.g. a PSP SAVEDATA folder) <see cref="IsFolder"/> is set and it travels as a single zip.
/// </summary>
public sealed record SaveItem(string Slot, SaveKind Kind, string LocalPath, string Emulator, string? Core = null, bool IsFolder = false, string? LegacyEmulator = null, string? FormerEmulator = null, string? ServerBaseName = null)
{
    // ServerBaseName: for a state, the game's name (RomM's file name without its extension). The state is then filed on the server the way RomM's own
    // player files its states, "<game> [yyyy-MM-dd HH-mm-ss-fff].state" (the local time it was written), not under this computer's file name.

    // LegacyEmulator: an older name this item was filed under on the server (RetroArch's usual core used to be just "retroarch"), still recognised when looking for the server's copy.
    // FormerEmulator: the name before RetroArch's saves were filed the way RomM's web player files them (by the core's plain name: "retroarch-stella2014" is now "stella2014"), also still recognised.

    /// <summary>Whether a server copy filed under <paramref name="serverEmulator"/> is this item's (a copy with no emulator named is anyone's).</summary>
    public bool IsFiledAs(string? serverEmulator) =>
        serverEmulator is null
        || string.Equals(serverEmulator, Emulator, StringComparison.OrdinalIgnoreCase)
        || (FormerEmulator is not null && string.Equals(serverEmulator, FormerEmulator, StringComparison.OrdinalIgnoreCase))
        || (LegacyEmulator is not null && string.Equals(serverEmulator, LegacyEmulator, StringComparison.OrdinalIgnoreCase));

    /// <summary>Name the file has on the server.</summary>
    public string ServerFileName =>
        IsFolder ? Path.GetFileName(LocalPath.TrimEnd('\\', '/')) + ".zip"
        : Kind == SaveKind.State && !string.IsNullOrWhiteSpace(ServerBaseName) ? $"{ServerBaseName.Trim()} [{StateStamp(LocalPath)}].state"
        : Path.GetFileName(LocalPath);

    /// <summary>The time a state was written, the way RomM's player writes it into a state's name (2026-11-21 14-52-58-014).</summary>
    internal static string StateStamp(string path) =>
        (File.Exists(path) ? File.GetLastWriteTime(path) : DateTime.Now).ToString("yyyy-MM-dd HH-mm-ss-fff", System.Globalization.CultureInfo.InvariantCulture);

    public bool Exists => IsFolder ? Directory.Exists(LocalPath) && Directory.EnumerateFileSystemEntries(LocalPath).Any() : File.Exists(LocalPath);
}

/// <summary>A save as the server describes it.</summary>
public sealed class RommSave
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("rom_id")] public int RomId { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("slot")] public string? Slot { get; set; }
    [JsonPropertyName("emulator")] public string? Emulator { get; set; }
    [JsonPropertyName("content_hash")] public string? ContentHash { get; set; }
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }
    [JsonPropertyName("origin_device_id")] public string? OriginDeviceId { get; set; }

    /// <summary>Changes whenever the server's copy changes (its hash when it has one, else its timestamp and size).</summary>
    public string Stamp => !string.IsNullOrEmpty(ContentHash) ? ContentHash : SyncStamp.FromTime(UpdatedAt, FileSizeBytes);
}

/// <summary>A save state as the server describes it.</summary>
public sealed class RommState
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("rom_id")] public int RomId { get; set; }
    [JsonPropertyName("file_name")] public string FileName { get; set; } = "";
    [JsonPropertyName("emulator")] public string? Emulator { get; set; }
    [JsonPropertyName("core")] public string? Core { get; set; }
    [JsonPropertyName("file_size_bytes")] public long FileSizeBytes { get; set; }
    [JsonPropertyName("updated_at")] public DateTimeOffset UpdatedAt { get; set; }

    public string Stamp => SyncStamp.FromTime(UpdatedAt, FileSizeBytes);
}

/// <summary>
/// A short description of the server's copy that changes when the copy does. The server reports the same time with more digits
/// right after an upload than when listing it later, so times are compared to the nearest second, not exactly.
/// </summary>
public static class SyncStamp
{
    public static string FromTime(DateTimeOffset updated, long size) => $"{updated.ToUnixTimeSeconds()}|{size}";

    /// <summary>True when two stamps describe the same server copy (including stamps written by earlier versions, which kept the full time).</summary>
    public static bool Same(string? a, string? b)
    {
        if (a == b) return true;
        if (a is null || b is null) return false;
        return Parse(a) is { } x && Parse(b) is { } y && x.size == y.size && Math.Abs(x.seconds - y.seconds) <= 1;
    }

    private static (long seconds, long size)? Parse(string stamp)
    {
        int bar = stamp.LastIndexOf('|');
        if (bar <= 0 || !long.TryParse(stamp[(bar + 1)..], out long size)) return null;
        string time = stamp[..bar];
        if (long.TryParse(time, out long unix)) return (unix, size);
        return DateTimeOffset.TryParse(time, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTimeOffset t) ? (t.ToUnixTimeSeconds(), size) : null;
    }
}

/// <summary>What the server holds for one item, in the form the sync logic needs.</summary>
public sealed record ServerCopy(int Id, string Stamp, string? ContentHash, DateTimeOffset UpdatedAt, long Size, string? FromDevice, string? Emulator = null, string? FileName = null);

/// <summary>What this computer holds for one item.</summary>
public sealed record LocalCopy(string Hash, DateTimeOffset UpdatedAt, long Size);

/// <summary>What was in step the last time this computer synced the item.</summary>
public sealed class SyncRecord
{
    public string LocalHash { get; set; } = "";
    public string ServerStamp { get; set; } = "";
    public int ServerId { get; set; }
    public DateTimeOffset SyncedAt { get; set; }
}
