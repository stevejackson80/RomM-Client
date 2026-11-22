using RommFrontend.Core.Json;
using RommFrontend.Core.Saves;
using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Storage;

/// <summary>
/// Several emulators keep a game's save inside their own (shared) folder, so two accounts on this computer would otherwise
/// share it, and one account's progress could be uploaded to the other's server. Before a game starts, a save held there
/// that belongs to another account is set aside in that account's own folder, and this account's own copy (set aside
/// earlier) is put back. Saves the app keeps in an account's own folder are not affected.
/// </summary>
public sealed class SharedSaveGuard
{
    private readonly AccountStore _accounts;
    private readonly AppPaths _paths;
    private readonly string _ownersFile;
    private readonly string _me;

    public SharedSaveGuard(AccountStore accounts, AppPaths paths, string accountId)
    {
        _accounts = accounts;
        _paths = paths;
        _me = accountId;
        _ownersFile = Path.Combine(paths.SharedRoot, "save-owners.json");
    }

    private Dictionary<string, string> LoadOwners()
    {
        try
        {
            if (File.Exists(_ownersFile)) return CoreJson.DeserializeIndented<Dictionary<string, string>>(File.ReadAllText(_ownersFile)) ?? new();
        }
        catch (System.Text.Json.JsonException) { }
        return new();
    }

    private static string Hash(string path) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..16].ToLowerInvariant();

    private bool IsShared(SaveItem item) =>
        Path.GetFullPath(item.LocalPath).StartsWith(Path.GetFullPath(_paths.Emulators) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Makes this account the owner of the saves in the emulators' shared folders. Returns how many were set aside or put back.</summary>
    public int Claim(IEnumerable<SaveItem> items)
    {
        Dictionary<string, string> owners = LoadOwners();
        string? original = _accounts.Original?.Id;
        int moved = 0;
        bool changed = false;
        foreach (SaveItem? item in items.Where(IsShared))
        {
            string key = Path.GetFullPath(item.LocalPath);
            // A save nobody has claimed was made before accounts existed, so it is the original account's.
            string owner = owners.TryGetValue(key, out string? o) ? o : original ?? _me;
            if (owner != _me)
            {
                if (item.Exists && _accounts.Find(owner) is { } other)
                {
                    Park(_accounts.PathsFor(other), key, item.IsFolder);
                    moved++;
                }
                if (Unpark(_paths, key, item.IsFolder)) moved++;
            }
            if (!owners.TryGetValue(key, out string? recorded) || recorded != _me) { owners[key] = _me; changed = true; }
        }
        if (changed)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_ownersFile)!);
            File.WriteAllText(_ownersFile, CoreJson.SerializeIndented(owners));
        }
        return moved;
    }

    private static string Slot(AppPaths owner, string key) => Path.Combine(owner.Parked, Hash(key));

    private static void Park(AppPaths owner, string key, bool isFolder)
    {
        string slot = Slot(owner, key);
        if (Directory.Exists(slot)) Directory.Delete(slot, true);
        Directory.CreateDirectory(slot);
        string target = Path.Combine(slot, "item");
        if (isFolder) Directory.Move(key, target); else File.Move(key, target);
    }

    private static bool Unpark(AppPaths me, string key, bool isFolder)
    {
        string parked = Path.Combine(Slot(me, key), "item");
        if (isFolder ? !Directory.Exists(parked) : !File.Exists(parked)) return false;
        if (isFolder ? Directory.Exists(key) : File.Exists(key)) return false;   // something is there that is not ours to replace
        Directory.CreateDirectory(Path.GetDirectoryName(key)!);
        if (isFolder) Directory.Move(parked, key); else File.Move(parked, key);
        Directory.Delete(Slot(me, key), true);
        return true;
    }
}
