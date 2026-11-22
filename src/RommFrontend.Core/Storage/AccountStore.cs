using RommFrontend.Core.Json;
using System.Security.Cryptography;
using System.Text;

namespace RommFrontend.Core.Storage;

/// <summary>One saved sign-in: a user on a RomM server. Its secret and settings live in its own settings file.</summary>
public sealed class AccountEntry
{
    public string Id { get; set; } = "";
    public string ServerUrl { get; set; } = "";
    /// <summary>The name used to sign in (empty for an API token).</summary>
    public string Username { get; set; } = "";
    /// <summary>The name the server shows for the user, learned after the first connection.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>True when the account's picture has been saved to its folder.</summary>
    public bool HasAvatar { get; set; }
    /// <summary>
    /// The account that was in use before accounts existed keeps everything where it was (the data folder itself), so nothing
    /// is moved when the app is updated. Every other account gets a folder of its own.
    /// </summary>
    public bool IsOriginal { get; set; }

    public string Label => !string.IsNullOrWhiteSpace(DisplayName) ? DisplayName : !string.IsNullOrWhiteSpace(Username) ? Username : "API token";
    public string Host => Uri.TryCreate(ServerUrl, UriKind.Absolute, out Uri? u) ? u.Authority : ServerUrl;
}

public sealed class AccountIndex
{
    public List<AccountEntry> Accounts { get; set; } = new();
    public string? ActiveId { get; set; }
}

/// <summary>
/// The list of accounts, kept in the shared data folder. It also says where each account's data lives: its own folder, the
/// folder of its server (shared by every account on that server, so a game is downloaded once) and the shared folder.
/// </summary>
public sealed class AccountStore
{
    private readonly string _sharedRoot;
    private readonly string _file;

    public AccountStore(string sharedRoot)
    {
        _sharedRoot = sharedRoot;
        _file = Path.Combine(sharedRoot, "accounts.json");
        Index = Load();
    }

    public AccountIndex Index { get; private set; }
    public IReadOnlyList<AccountEntry> Accounts => Index.Accounts;
    public AccountEntry? Active => Index.Accounts.FirstOrDefault(a => a.Id == Index.ActiveId) ?? Index.Accounts.FirstOrDefault();
    public AccountEntry? Original => Index.Accounts.FirstOrDefault(a => a.IsOriginal);
    public AccountEntry? Find(string id) => Index.Accounts.FirstOrDefault(a => a.Id == id);

    private AccountIndex Load()
    {
        try
        {
            if (File.Exists(_file)) return CoreJson.DeserializeIndented<AccountIndex>(File.ReadAllText(_file)) ?? new();
        }
        catch (System.Text.Json.JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(_sharedRoot);
        string tmp = _file + ".tmp";
        File.WriteAllText(tmp, CoreJson.SerializeIndented(Index));
        File.Move(tmp, _file, overwrite: true);
    }

    // ------------------------------------------------------------------ where things are

    /// <summary>The folder with the account's own data.</summary>
    public string AccountRoot(AccountEntry a) => a.IsOriginal ? _sharedRoot : Path.Combine(_sharedRoot, "accounts", a.Id);

    /// <summary>The account's settings file. The original account's stays where it always was.</summary>
    public string SettingsFile(AccountEntry a, string originalSettingsFile) => a.IsOriginal ? originalSettingsFile : Path.Combine(AccountRoot(a), "settings.json");

    /// <summary>Settings that apply to every account (window mode, update choices).</summary>
    public string GlobalSettingsFile => Path.Combine(_sharedRoot, "app.json");

    /// <summary>The folder with what belongs to the server: downloaded games, firmware, soundtracks, covers.</summary>
    public string ServerRoot(AccountEntry a)
    {
        AccountEntry? original = Original;
        if (original is not null && SameServer(original.ServerUrl, a.ServerUrl)) return _sharedRoot;   // the original server's downloads stay where they are
        return Path.Combine(_sharedRoot, "servers", ServerKey(a.ServerUrl));
    }

    public AppPaths PathsFor(AccountEntry a) => new(AccountRoot(a), ServerRoot(a), _sharedRoot);

    public static bool SameServer(string a, string b) => string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string url) => (url ?? "").Trim().TrimEnd('/');

    internal static string ServerKey(string url) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Normalize(url).ToLowerInvariant())))[..10].ToLowerInvariant();

    // ------------------------------------------------------------------ changing the list

    /// <summary>Adds an account (or, if the same user on the same server exists, returns that one) and makes it the active one.</summary>
    public AccountEntry Add(string serverUrl, string username, bool original = false)
    {
        AccountEntry? existing = Index.Accounts.FirstOrDefault(a => SameServer(a.ServerUrl, serverUrl) && string.Equals(a.Username, username, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) { Index.ActiveId = existing.Id; Save(); return existing; }

        AccountEntry entry = new() { Id = Guid.NewGuid().ToString("N")[..10], ServerUrl = serverUrl, Username = username, IsOriginal = original };
        Index.Accounts.Add(entry);
        Index.ActiveId = entry.Id;
        Save();
        return entry;
    }

    public void SetActive(string id)
    {
        if (Find(id) is null) return;
        Index.ActiveId = id;
        Save();
    }

    /// <summary>
    /// Forgets an account and deletes its own data. The original account's data shares the main folder, so only its own files
    /// are deleted. Downloaded games and the emulators are never touched.
    /// </summary>
    /// <summary>What an account is protected by: whether a password (or API token) is saved to check against, and which of the two it is.</summary>
    public (bool CanCheck, bool IsToken) SecretInfo(AccountEntry a, string originalSettingsFile)
    {
        AppSettings settings = new SettingsStore(SettingsFile(a, originalSettingsFile), GlobalSettingsFile).Load();
        return (!string.IsNullOrEmpty(settings.GetSecret()), settings.SecretIsToken);
    }

    /// <summary>
    /// Whether what was typed is the account's own password (or API token), which only its owner knows: the check made before the
    /// account may be removed from this computer. It is made against the copy saved here, so it works offline. An account with
    /// nothing saved (or nothing that can be read back) has nothing to check, so it passes.
    /// </summary>
    public bool OwnerProved(AccountEntry a, string originalSettingsFile, string typed)
    {
        string? secret = new SettingsStore(SettingsFile(a, originalSettingsFile), GlobalSettingsFile).Load().GetSecret();
        if (string.IsNullOrEmpty(secret)) return true;
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(secret), System.Text.Encoding.UTF8.GetBytes(typed ?? ""));
    }

    public void Remove(string id, string originalSettingsFile)
    {
        if (Find(id) is not { } a) return;
        string root = AccountRoot(a);
        try
        {
            if (!a.IsOriginal)
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            else
            {
                foreach (string? file in new[] { originalSettingsFile, "library.json", "history.json", "stats-outbox.json", "saves-sync.json", "saves-pending.json", "avatar.img" })
                    DeleteFile(file.Contains(Path.DirectorySeparatorChar) || Path.IsPathRooted(file) ? file : Path.Combine(root, file));
                foreach (string? dir in new[] { "saves", "states", "save-backups", "parked" })
                    if (Directory.Exists(Path.Combine(root, dir))) Directory.Delete(Path.Combine(root, dir), true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* leftovers are harmless; the account is gone from the list */ }

        Index.Accounts.Remove(a);
        if (Index.ActiveId == id) Index.ActiveId = Index.Accounts.FirstOrDefault()?.Id;
        Save();
    }

    private static void DeleteFile(string path) { if (File.Exists(path)) File.Delete(path); }
}
