namespace RommFrontend.Core.Saves;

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
