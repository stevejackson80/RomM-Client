using RommFrontend.Core.Json;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using RommFrontend.Core.Api;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Saves;

/// <summary>How one save stands: what this computer has, what the server has, and what to do about it.</summary>
public sealed record SaveStatus(SaveItem Item, LocalCopy? Local, ServerCopy? Server, SaveAction Action);

/// <summary>The result of looking at a game's saves. <see cref="Online"/> is false when the server could not be asked.</summary>
public sealed record SaveCheck(bool Online, IReadOnlyList<SaveStatus> Items)
{
    /// <summary>The saves the player has to decide about before the game starts: a server copy that differs from this computer's.</summary>
    public IReadOnlyList<SaveStatus> NeedingChoice => Items.Where(i => i.Action is SaveAction.Download or SaveAction.Conflict).ToList();
}

/// <summary>
/// Keeps each game's save data in step with the RomM server: looks at both sides, downloads the server's copy when the
/// player wants it, uploads this computer's copy after play, and never replaces a local save without keeping a backup.
/// </summary>
public sealed class SaveSyncService
{
    private const int KeepBackups = 5;

    private readonly AppPaths _paths;
    private readonly Func<RommApiClient?> _client;
    private readonly Func<string?> _deviceId;
    private readonly string _manifestFile;
    private readonly object _gate = new();
    private Dictionary<string, SyncRecord> _records;

    public SaveSyncService(AppPaths paths, Func<RommApiClient?> client, Func<string?> deviceId)
    {
        _paths = paths;
        _client = client;
        _deviceId = deviceId;
        _manifestFile = Path.Combine(paths.Root, "saves-sync.json");
        _records = LoadRecords();
    }

    public string BackupRoot => Path.Combine(_paths.Root, "save-backups");

    // ------------------------------------------------------------------ looking

    public async Task<SaveCheck> InspectAsync(int romId, IReadOnlyList<SaveItem> items, CancellationToken ct)
    {
        var client = _client();
        List<RommSave>? saves = null;
        List<RommState>? states = null;
        var online = false;
        if (client is not null)
        {
            try
            {
                if (items.Any(i => i.Kind == SaveKind.Save)) saves = await client.GetSavesAsync(romId, ct);
                if (items.Any(i => i.Kind == SaveKind.State)) states = await client.GetStatesAsync(romId, ct);
                online = true;
            }
            catch (RommApiException) { /* offline or no permission: judge by this computer alone */ }
        }

        var result = new List<SaveStatus>();
        foreach (var item in items)
        {
            var local = Describe(item);
            var server = online ? FindServer(item, saves, states) : null;
            var action = online ? SaveDecision.Decide(local, server, GetRecord(romId, item)) : SaveAction.None;
            result.Add(new SaveStatus(item, local, server, action));
        }
        return new SaveCheck(online, result);
    }

    private static ServerCopy? FindServer(SaveItem item, List<RommSave>? saves, List<RommState>? states)
    {
        if (item.Kind == SaveKind.Save)
        {
            var s = saves?.Where(x => string.Equals(x.Slot, item.Slot, StringComparison.OrdinalIgnoreCase) && item.IsFiledAs(x.Emulator))
                           .OrderByDescending(x => x.UpdatedAt).FirstOrDefault();
            return s is null ? null : new ServerCopy(s.Id, s.Stamp, s.ContentHash, s.UpdatedAt, s.FileSizeBytes, s.OriginDeviceId, s.Emulator);
        }
        // A resume point belongs to the emulator (and RetroArch core) that made it: another one cannot load it, so a state
        // with the same file name from a different emulator is not this item's copy.
        var st = states?.Where(x => string.Equals(x.FileName, item.ServerFileName, StringComparison.OrdinalIgnoreCase) && item.IsFiledAs(x.Emulator))
                        .OrderByDescending(x => x.UpdatedAt).FirstOrDefault();
        return st is null ? null : new ServerCopy(st.Id, st.Stamp, null, st.UpdatedAt, st.FileSizeBytes, null, st.Emulator);
    }

    /// <summary>This computer's copy, or null when there is none.</summary>
    public static LocalCopy? Describe(SaveItem item)
    {
        if (!item.Exists) return null;
        if (!item.IsFolder)
        {
            var info = new FileInfo(item.LocalPath);
            return new LocalCopy(HashFile(item.LocalPath), info.LastWriteTimeUtc, info.Length);
        }
        var files = Directory.EnumerateFiles(item.LocalPath, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList();
        using var md5 = MD5.Create();
        foreach (var f in files)
        {
            var rel = Path.GetRelativePath(item.LocalPath, f).Replace('\\', '/');
            var nameBytes = System.Text.Encoding.UTF8.GetBytes(rel + "\n");
            md5.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);
            var content = File.ReadAllBytes(f);
            md5.TransformBlock(content, 0, content.Length, null, 0);
        }
        md5.TransformFinalBlock([], 0, 0);
        var hash = Convert.ToHexString(md5.Hash!).ToLowerInvariant();
        var newest = files.Count == 0 ? DateTime.UtcNow : files.Max(f => File.GetLastWriteTimeUtc(f));
        return new LocalCopy(hash, newest, files.Sum(f => new FileInfo(f).Length));
    }

    public static string HashFile(string path)
    {
        using var md5 = MD5.Create();
        using var s = File.OpenRead(path);
        return Convert.ToHexString(md5.ComputeHash(s)).ToLowerInvariant();
    }

    // ------------------------------------------------------------------ changing things

    /// <summary>Takes the server's copy: keeps a backup of what was here, then replaces it.</summary>
    public async Task DownloadAsync(int romId, SaveStatus status, CancellationToken ct)
    {
        var client = _client() ?? throw new InvalidOperationException("Not connected to your server.");
        var item = status.Item;
        var server = status.Server ?? throw new InvalidOperationException("The server has no copy of this save.");

        var tmp = Path.Combine(_paths.Downloads, "save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_paths.Downloads);
        try
        {
            if (item.Kind == SaveKind.Save) await client.DownloadSaveAsync(server.Id, _deviceId(), tmp, ct);
            else await client.DownloadStateAsync(server.Id, tmp, ct);
            if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0) throw new IOException("The server sent an empty save.");

            BackupLocal(romId, item);
            Place(item, tmp);
        }
        finally { try { File.Delete(tmp); } catch (IOException) { } }

        var local = Describe(item);
        SetRecord(romId, item, new SyncRecord { LocalHash = local?.Hash ?? "", ServerStamp = server.Stamp, ServerId = server.Id, SyncedAt = DateTimeOffset.UtcNow });
        if (item.Kind == SaveKind.Save && _deviceId() is { } dev) await client.ConfirmSaveDownloadedAsync(server.Id, dev, local?.Hash, ct);
    }

    /// <summary>
    /// Sends this computer's copy to the server (replacing the server's copy of the same slot). Returns false when there is
    /// nothing local to send.
    /// </summary>
    public async Task<bool> UploadAsync(int romId, SaveStatus status, CancellationToken ct)
    {
        var client = _client() ?? throw new InvalidOperationException("Not connected to your server.");
        var item = status.Item;
        if (!item.Exists) return false;
        var local = Describe(item)!;

        var tmp = item.IsFolder ? Path.Combine(_paths.Downloads, "save-" + Guid.NewGuid().ToString("N") + ".zip") : item.LocalPath;
        try
        {
            if (item.IsFolder)
            {
                Directory.CreateDirectory(_paths.Downloads);
                ZipFile.CreateFromDirectory(item.LocalPath, tmp);
            }
            var device = _deviceId();
            if (item.Kind == SaveKind.Save)
            {
                var saved = status.Server is { } s && !NeedsRelabel(item, s)
                    ? await client.UpdateSaveAsync(s.Id, device ?? "", local.Hash, tmp, item.ServerFileName, ct)
                    : await client.UploadSaveAsync(romId, item.Slot, item.Emulator, device, local.Hash, tmp, item.ServerFileName, overwrite: true, ct);
                SetRecord(romId, item, new SyncRecord { LocalHash = local.Hash, ServerStamp = saved.Stamp, ServerId = saved.Id, SyncedAt = DateTimeOffset.UtcNow });
            }
            else
            {
                var saved = status.Server is { } s && !NeedsRelabel(item, s)
                    ? await client.UpdateStateAsync(s.Id, tmp, item.ServerFileName, ct)
                    : await client.UploadStateAsync(romId, item.Emulator, tmp, item.ServerFileName, ct);
                SetRecord(romId, item, new SyncRecord { LocalHash = local.Hash, ServerStamp = saved.Stamp, ServerId = saved.Id, SyncedAt = DateTimeOffset.UtcNow });
            }
            return true;
        }
        finally { if (item.IsFolder) try { File.Delete(tmp); } catch (IOException) { } }
    }

    /// <summary>True when the server's copy is filed under an older name than this item's, so the upload files it under the right one (a state moves; a save starts that name's history).</summary>
    private static bool NeedsRelabel(SaveItem item, ServerCopy server) =>
        server.Emulator is { } filed && !string.Equals(filed, item.Emulator, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// "Start fresh": the local copy is backed up and removed so the game begins with nothing. The record is set so that
    /// whatever the game saves next counts as a change on this computer only, and replaces the server's copy at the next sync.
    /// </summary>
    public void StartFresh(int romId, SaveStatus status)
    {
        BackupLocal(romId, status.Item);
        RemoveLocal(status.Item);
        SetRecord(romId, status.Item, new SyncRecord
        {
            LocalHash = "",
            ServerStamp = status.Server?.Stamp ?? "",
            ServerId = status.Server?.Id ?? 0,
            SyncedAt = DateTimeOffset.UtcNow,
        });
    }

    /// <summary>Moves a local copy aside (a backup is kept) without touching what the server holds.</summary>
    public void DiscardLocal(int romId, SaveStatus status)
    {
        BackupLocal(romId, status.Item);
        RemoveLocal(status.Item);
    }

    /// <summary>
    /// "Keep this computer's save": it will replace the server's copy at the next sync. The record is set so that the local
    /// copy counts as changed and the server's as unchanged.
    /// </summary>
    public void KeepLocal(int romId, SaveStatus status) =>
        SetRecord(romId, status.Item, new SyncRecord
        {
            LocalHash = "",
            ServerStamp = status.Server?.Stamp ?? "",
            ServerId = status.Server?.Id ?? 0,
            SyncedAt = DateTimeOffset.UtcNow,
        });

    /// <summary>
    /// After play: sends everything this computer changed. Returns how many items were uploaded. If the server can't be
    /// reached (or an upload fails) the game is remembered and tried again by <see cref="PushPendingAsync"/>.
    /// </summary>
    public async Task<int> PushChangesAsync(int romId, IReadOnlyList<SaveItem> items, CancellationToken ct)
    {
        var check = await InspectAsync(romId, items, ct);
        if (!check.Online) { AddPending(romId, items); return 0; }
        var sent = 0;
        var failed = false;
        foreach (var s in check.Items)
        {
            // Conflict here means the server changed too while this game was open; leave it for the next start to ask about.
            if (s.Action != SaveAction.Upload) continue;
            try { if (await UploadAsync(romId, s, ct)) sent++; }
            catch (RommApiException) { failed = true; }
        }
        if (failed) AddPending(romId, items); else RemovePending(romId);
        return sent;
    }

    /// <summary>Retries games whose saves could not be sent earlier (offline, or the server refused). Returns how many uploads succeeded.</summary>
    public async Task<int> PushPendingAsync(CancellationToken ct)
    {
        List<PendingGame> pending;
        lock (_gate) pending = LoadPending();
        var sent = 0;
        foreach (var p in pending)
        {
            ct.ThrowIfCancellationRequested();
            sent += await PushChangesAsync(p.RomId, p.Items, ct);
        }
        return sent;
    }

    public int PendingCount { get { lock (_gate) return LoadPending().Count; } }

    internal sealed record PendingGame(int RomId, List<SaveItem> Items);

    private string PendingFile => Path.Combine(_paths.Root, "saves-pending.json");

    private List<PendingGame> LoadPending()
    {
        try { if (File.Exists(PendingFile)) return CoreJson.DeserializeIndented<List<PendingGame>>(File.ReadAllText(PendingFile)) ?? new(); }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        return new();
    }

    private void SavePending(List<PendingGame> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PendingFile)!);
            File.WriteAllText(PendingFile, CoreJson.SerializeIndented(list));
        }
        catch (IOException) { }
    }

    private void AddPending(int romId, IReadOnlyList<SaveItem> items)
    {
        lock (_gate)
        {
            var list = LoadPending();
            list.RemoveAll(p => p.RomId == romId);
            list.Add(new PendingGame(romId, items.ToList()));
            SavePending(list);
        }
    }

    private void RemovePending(int romId)
    {
        lock (_gate)
        {
            var list = LoadPending();
            if (list.RemoveAll(p => p.RomId == romId) > 0) SavePending(list);
        }
    }

    // ------------------------------------------------------------------ renaming what the server already holds

    /// <summary>How the tidy-up went.</summary>
    public sealed record RelabelResult(int States, int Saves, int Failed);

    /// <summary>
    /// The name RomM files this under now: RetroArch's states and saves were filed as "retroarch-stella2014" (or plain "retroarch" for the
    /// platform's original core); RomM's web player files them as "stella2014". Null for anything else.
    /// </summary>
    internal static string? CurrentLabel(string? filedAs, string? platformSlug)
    {
        if (string.IsNullOrEmpty(filedAs)) return null;
        if (filedAs.StartsWith("retroarch-", StringComparison.OrdinalIgnoreCase) && filedAs.Length > "retroarch-".Length) return filedAs["retroarch-".Length..];
        // plain "retroarch" is the platform's original core, which PlayStation, PSP and DS never had (their own emulators play them)
        if (string.Equals(filedAs, "retroarch", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(platformSlug) && Emulators.PlatformCatalog.Canonical(platformSlug) is not ("psx" or "psp" or "nds"))
            return Emulators.PlatformCatalog.LegacyCore(platformSlug) is { } core ? Emulators.EmulatorManager.RetroArchIdentityFor(core) : null;
        return null;
    }

    /// <summary>
    /// Re-files the player's RetroArch states and saves on the server under the names RomM's web player uses. A state is uploaded again under
    /// the same file name with the new emulator name, which makes the server move it. A save is uploaded under the new name (each version, oldest
    /// first, so its history comes with it) and the old copies are removed once that worked. Nothing that is not RetroArch's is touched.
    /// </summary>
    /// <param name="platformSlugOf">The platform of a game, by its RomM id (needed for the ones filed as plain "retroarch").</param>
    public async Task<RelabelResult> RelabelServerAsync(Func<int, string?> platformSlugOf, IProgress<string>? progress, CancellationToken ct)
    {
        var client = _client() ?? throw new InvalidOperationException("Not connected to your server.");
        var states = 0;
        var saves = 0;
        var failed = 0;
        Directory.CreateDirectory(_paths.Downloads);

        foreach (var state in (await client.GetAllStatesAsync(ct)).Where(s => CurrentLabel(s.Emulator, platformSlugOf(s.RomId)) is not null).ToList())
        {
            ct.ThrowIfCancellationRequested();
            var label = CurrentLabel(state.Emulator, platformSlugOf(state.RomId))!;
            var tmp = Path.Combine(_paths.Downloads, "relabel-" + Guid.NewGuid().ToString("N"));
            progress?.Report($"{state.FileName} \u2192 {label}");
            try
            {
                await client.DownloadStateAsync(state.Id, tmp, ct);
                await client.UploadStateAsync(state.RomId, label, tmp, state.FileName, ct);
                states++;
            }
            catch (RommApiException) { failed++; }
            finally { try { File.Delete(tmp); } catch (IOException) { } }
        }

        var oldSaves = (await client.GetAllSavesAsync(ct)).Where(s => CurrentLabel(s.Emulator, platformSlugOf(s.RomId)) is not null).ToList();
        foreach (var group in oldSaves.GroupBy(s => (s.RomId, s.Slot, Label: CurrentLabel(s.Emulator, platformSlugOf(s.RomId))!)))
        {
            ct.ThrowIfCancellationRequested();
            var copied = true;
            foreach (var save in group.OrderBy(s => s.UpdatedAt))
            {
                var tmp = Path.Combine(_paths.Downloads, "relabel-" + Guid.NewGuid().ToString("N"));
                progress?.Report($"{save.FileName} \u2192 {group.Key.Label}");
                try
                {
                    await client.DownloadSaveAsync(save.Id, null, tmp, ct);
                    await client.UploadSaveAsync(save.RomId, save.Slot ?? "autosave", group.Key.Label, _deviceId(), HashFile(tmp), tmp, save.FileName, overwrite: true, ct);
                }
                catch (RommApiException) { copied = false; failed++; }
                finally { try { File.Delete(tmp); } catch (IOException) { } }
            }
            if (!copied) continue;   // keep the old copies until every version is safely under the new name
            try { await client.DeleteSavesAsync(group.Select(s => s.Id).ToList(), ct); saves += group.Count(); }
            catch (RommApiException) { failed++; }
        }
        return new RelabelResult(states, saves, failed);
    }

    // ------------------------------------------------------------------ local files
    private void BackupLocal(int romId, SaveItem item)
    {
        if (!item.Exists) return;
        var dir = Path.Combine(BackupRoot, romId.ToString(), DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(dir);
        var name = (item.Kind == SaveKind.State ? "state-" : "save-") + item.Slot + "-" + Path.GetFileName(item.LocalPath.TrimEnd('\\', '/'));
        var dest = Path.Combine(dir, AppPaths.Safe(name));
        if (item.IsFolder) CopyDirectory(item.LocalPath, dest); else File.Copy(item.LocalPath, dest, overwrite: true);

        var romDir = Path.Combine(BackupRoot, romId.ToString());
        foreach (var old in Directory.GetDirectories(romDir).OrderByDescending(d => d, StringComparer.Ordinal).Skip(KeepBackups))
            try { Directory.Delete(old, true); } catch (IOException) { }
    }

    private static void RemoveLocal(SaveItem item)
    {
        if (item.IsFolder) { if (Directory.Exists(item.LocalPath)) Directory.Delete(item.LocalPath, true); }
        else if (File.Exists(item.LocalPath)) File.Delete(item.LocalPath);
    }

    private static void Place(SaveItem item, string downloaded)
    {
        if (!item.IsFolder)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(item.LocalPath)!);
            File.Move(downloaded, item.LocalPath, overwrite: true);
            return;
        }
        var staging = downloaded + ".x";
        try
        {
            ZipFile.ExtractToDirectory(downloaded, staging, overwriteFiles: true);
            if (Directory.Exists(item.LocalPath)) Directory.Delete(item.LocalPath, true);
            Directory.CreateDirectory(Path.GetDirectoryName(item.LocalPath.TrimEnd('\\', '/'))!);
            Directory.Move(staging, item.LocalPath);
        }
        finally { try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (IOException) { } }
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(dst, Path.GetRelativePath(src, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, overwrite: true);
        }
    }

    // ------------------------------------------------------------------ what was last in step

    private static string Key(int romId, SaveItem item) => $"{romId}|{item.Kind}|{item.Slot}|{item.LegacyEmulator ?? item.FormerEmulator ?? item.Emulator}";   // the old name keeps existing sync records valid

    public SyncRecord? GetRecord(int romId, SaveItem item)
    {
        lock (_gate) return _records.TryGetValue(Key(romId, item), out var r) ? r : null;
    }

    private void SetRecord(int romId, SaveItem item, SyncRecord record)
    {
        lock (_gate)
        {
            _records[Key(romId, item)] = record;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_manifestFile)!);
                var tmp = _manifestFile + ".tmp";
                File.WriteAllText(tmp, CoreJson.SerializeIndented(_records));
                File.Move(tmp, _manifestFile, overwrite: true);
            }
            catch (IOException) { /* the next sync just re-compares */ }
        }
    }

    private Dictionary<string, SyncRecord> LoadRecords()
    {
        try
        {
            if (File.Exists(_manifestFile))
                return CoreJson.DeserializeIndented<Dictionary<string, SyncRecord>>(File.ReadAllText(_manifestFile)) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        return new();
    }
}
