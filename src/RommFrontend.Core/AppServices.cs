using RommFrontend.Core.Api;
using RommFrontend.Core.Discord;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core;

/// <summary>Composition root: one instance for the app's lifetime.</summary>
public sealed class AppServices
{
    private readonly SettingsStore _store;
    private string _originalSettingsFile = SettingsStore.DefaultFile;

    /// <summary>The accounts on this computer and where each one's data lives.</summary>
    public AccountStore Accounts { get; }
    /// <summary>The account in use, or null before the first one is set up.</summary>
    public AccountEntry? ActiveAccount { get; private set; }
    /// <summary>Sets aside saves that another account left in the emulators' shared folders (see <see cref="SharedSaveGuard"/>).</summary>
    public SharedSaveGuard SaveGuard => new(Accounts, Paths, ActiveAccount?.Id ?? "");

    public AppSettings Settings { get; }
    public AppPaths Paths { get; }
    public LibraryService Library { get; }
    public CacheService Cache { get; }
    public EmulatorManager Emulators { get; private set; }

    /// <summary>Gives the emulators another web client (a test's, so that checking for emulator updates never reaches the internet).</summary>
    internal void UseEmulatorHttp(HttpClient http, EmulatorHost? host = null) => Emulators = new EmulatorManager(Paths, Settings, host, () => _store.Save(Settings), http);
    public SaveSyncService Saves { get; }
    public PlayHistory History { get; }
    public StatsService Stats { get; }
    /// <summary>Shows the game being played on the player's Discord profile, when they have turned that on.</summary>
    public DiscordPresence Presence { get; }
    /// <summary>What the app has been doing lately, in memory only: attached to a problem report if the player chooses to.</summary>
    public ActivityLog Activity { get; } = new();
    /// <summary>What each emulator last printed, and its log files: attached to a problem report if the player chooses to.</summary>
    public EmulatorLogs EmulatorLogs { get; } = new();
    /// <summary>Error reports, feedback and problem reports, sent only when the player asks.</summary>
    public ReportService Reports { get; internal set; }
    public RommApiClient? Client { get; private set; }

    private AppServices(SettingsStore store, AppSettings settings, AppPaths paths, AccountStore accounts, AccountEntry? active)
    {
        _store = store;
        Accounts = accounts;
        ActiveAccount = active;
        Settings = settings;
        Paths = paths;
        Library = new LibraryService(paths) { Notes = line => Activity.Add(line) };
        History = new PlayHistory(paths.HistoryFile);
        Stats = new StatsService(paths.StatsOutboxFile, () => string.IsNullOrEmpty(Settings.DeviceId) ? null : Settings.DeviceId);
        Presence = new DiscordPresence(() => Settings);
        Reports = new ReportService(settings, Activity, () => Accounts.Accounts.Select(a => a.Username));
        Cache = new CacheService(paths, () => Client);
        Emulators = new EmulatorManager(paths, settings, null, () => _store.Save(settings));
        Saves = new SaveSyncService(paths, () => Client, () => string.IsNullOrEmpty(Settings.DeviceId) ? null : Settings.DeviceId);

        // A platform whose default RetroArch core changed keeps the one the player already has installed (once).
        if (!settings.FormerCoreDefaultsKept && Library.Current is { } snapshot)
        {
            Emulators.KeepFormerDefaults(snapshot.Platforms.Select(p => p.Slug));
            _store.Save(settings);
        }
    }

    /// <summary>
    /// Opens the app for an account: the given one, else the one used last. The first time after an update, whoever was signed in
    /// becomes the original account, with all its data where it already was.
    /// </summary>
    public static AppServices Create(string? accountId = null)
    {
        string originalFile = SettingsStore.DefaultFile;
        AppSettings bootstrap = new SettingsStore(originalFile).Load();
        string sharedRoot = string.IsNullOrWhiteSpace(bootstrap.DataRoot) ? new AppPaths().Root : bootstrap.DataRoot;
        return CreateAt(sharedRoot, originalFile, accountId);
    }

    /// <summary>The same with the folders given (so tests can use their own).</summary>
    internal static AppServices CreateAt(string sharedRoot, string originalFile, string? accountId)
    {
        AppSettings bootstrap = new SettingsStore(originalFile).Load();
        AccountStore accounts = new(sharedRoot);

        if (accounts.Accounts.Count == 0 && bootstrap.IsConfigured)
            accounts.Add(bootstrap.ServerUrl, bootstrap.Username, original: true);

        AccountEntry? active = accountId is not null ? accounts.Find(accountId) : null;
        active ??= accounts.Active;
        if (active is not null && accounts.Index.ActiveId != active.Id) accounts.SetActive(active.Id);

        // No account yet: the first one made will be the original, so it starts in the same files the app always used.
        AppPaths paths = active is null ? new AppPaths(sharedRoot) : accounts.PathsFor(active);
        string settingsFile = active is null ? originalFile : accounts.SettingsFile(active, originalFile);
        SettingsStore store = new(settingsFile, accounts.GlobalSettingsFile);
        AppSettings settings = store.Load();
        paths.EnsureCreated();

        AppServices svc = new(store, settings, paths, accounts, active) { _originalSettingsFile = originalFile };
        svc.Library.LoadCached();
        if (settings.IsConfigured) svc.Connect();
        return svc;
    }

    /// <summary>Tells the account list who is signed in now (called after a successful connection).</summary>
    public AccountEntry RegisterSignIn()
    {
        AccountEntry? entry = ActiveAccount;
        if (entry is null)
        {
            entry = Accounts.Add(Settings.ServerUrl, Settings.Username, original: Accounts.Accounts.Count == 0);
            ActiveAccount = entry;
        }
        else
        {
            entry.ServerUrl = Settings.ServerUrl;
            entry.Username = Settings.Username;
            Accounts.Save();
        }
        return entry;
    }

    /// <summary>
    /// Saves a new account's sign-in so it can be opened (the caller has already checked the details work), and returns it.
    /// </summary>
    public AccountEntry AddAccount(string serverUrl, string username, string secret, bool isToken)
    {
        AccountEntry entry = Accounts.Add(RommApiClient.NormalizeUrl(serverUrl), username);
        AppSettings settings = new SettingsStore(Accounts.SettingsFile(entry, _originalSettingsFile), Accounts.GlobalSettingsFile).Load();
        settings.ServerUrl = entry.ServerUrl;
        settings.Username = username;
        settings.SecretIsToken = isToken;
        settings.SetSecret(secret);
        Directory.CreateDirectory(Accounts.AccountRoot(entry));
        new SettingsStore(Accounts.SettingsFile(entry, _originalSettingsFile), Accounts.GlobalSettingsFile).Save(settings);
        return entry;
    }

    /// <summary>What an account is protected by (see <see cref="AccountStore.SecretInfo"/>).</summary>
    public (bool CanCheck, bool IsToken) AccountSecretInfo(AccountEntry account) => Accounts.SecretInfo(account, _originalSettingsFile);

    /// <summary>Whether what was typed is the account's own password or API token: only its owner may remove it.</summary>
    public bool OwnerProved(AccountEntry account, string typed) => Accounts.OwnerProved(account, _originalSettingsFile, typed);

    /// <summary>Forgets an account and its own data (downloaded games and emulators stay).</summary>
    public void RemoveAccount(string id) => Accounts.Remove(id, _originalSettingsFile);

    /// <summary>Raised when the account's name or picture was (re)read from the server, so screens showing them can redraw.</summary>
    public event Action? ProfileChanged;

    private string? _profileCheckedFor;

    /// <summary>
    /// Learns the account's name and picture from the server (once per connection) and keeps them for the account list and
    /// the top bar. Returns true when something changed, so the screen can redraw.
    /// </summary>
    public async Task<bool> RefreshProfileAsync(RommApiClient client, CancellationToken ct = default)
    {
        if (ActiveAccount is not { } account) return false;
        string key = client.BaseUrl + "|" + Settings.Username + "|" + Settings.ProtectedSecret?.Length;
        if (_profileCheckedFor == key) return false;
        UserProfile? profile;
        try { profile = await client.GetCurrentUserAsync(ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return false; }
        if (profile is null) return false;
        _profileCheckedFor = key;

        bool changed = false;
        if (!string.IsNullOrWhiteSpace(profile.Username) && account.DisplayName != profile.Username) { account.DisplayName = profile.Username; changed = true; }
        bool hasPicture = false;
        try { hasPicture = await client.DownloadAvatarAsync(profile, Paths.AvatarFile, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { /* keep the old picture */ hasPicture = account.HasAvatar; }
        if (account.HasAvatar != hasPicture) { account.HasAvatar = hasPicture; changed = true; }
        if (changed) Accounts.Save();
        if (changed || hasPicture) ProfileChanged?.Invoke();
        return changed || hasPicture;
    }

    public void Connect()
    {
        Client?.Dispose();
        Client = new RommApiClient(Settings.ServerUrl, Settings.Username, Settings.GetSecret(), Settings.SecretIsToken);
    }

    /// <summary>Raised (on any thread) when playtime or a game's progress changed, so open screens can refresh.</summary>
    public event Action? StatsChanged;

    /// <summary>A game was closed: keep its time, show it at once, and tell the server when it can be reached.</summary>
    public async Task NoteSessionAsync(int romId, DateTime startUtc, DateTime endUtc)
    {
        if (!Stats.Record(romId, startUtc, endUtc)) return;
        RommRom? rom = Library.Current?.AllRoms.FirstOrDefault(r => r.Id == romId);
        if (rom is not null)
        {
            rom.RomUser ??= new RommRomUser { Id = -1 };
            rom.RomUser.LastPlayed = endUtc;
        }
        StatsChanged?.Invoke();
        await SyncStatsAsync();
    }

    /// <summary>Sends any waiting play sessions and re-reads the server's totals. Safe to call at any time.</summary>
    public async Task SyncStatsAsync()
    {
        RommApiClient? client = Client;
        if (client is null) return;
        try
        {
            await RefreshUserNameAsync(client);
            await EnsureDeviceAsync(client);
            await Stats.FlushAsync(client, CancellationToken.None);
            if (await Library.RefreshPlaytimeAsync(client, CancellationToken.None)) StatsChanged?.Invoke();
        }
        catch (Exception) { /* stats are best-effort; the outbox keeps anything unsent */ }
    }

    private string? _userCheckedFor;

    /// <summary>Learns the account's username from the server (once per connection) for emulators that need a player name.</summary>
    public async Task RefreshUserNameAsync(RommApiClient client)
    {
        string key = client.BaseUrl + "|" + Settings.Username + "|" + Settings.ProtectedSecret?.Length;
        if (_userCheckedFor == key) return;
        if (await client.GetCurrentUsernameAsync() is not { Length: > 0 } name) return; // offline: keep what we knew
        _userCheckedFor = key;
        if (Settings.ServerUser != name) { Settings.ServerUser = name; SaveSettings(); }
    }

    private string? _deviceCheckedFor;

    /// <summary>Registers this computer with the server (once per connection) so play sessions are filed under it.</summary>
    public async Task EnsureDeviceAsync(RommApiClient client)
    {
        string owner = $"{client.BaseUrl}|{Settings.Username}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Settings.ProtectedSecret ?? "")))[..12]}";
        if (_deviceCheckedFor == owner) return;
        string? saved = Settings.DeviceOwner == owner ? Settings.DeviceId : null; // issued to a different server or login: don't reuse
        string? version = typeof(AppServices).Assembly.GetName().Version?.ToString(3);
        string? id = await StatsService.EnsureDeviceAsync(client, saved, DeviceRegistration.ForThisComputer(version), CancellationToken.None);
        if (id is null) return; // couldn't reach the server; try again next time
        _deviceCheckedFor = owner;
        if (Settings.DeviceId != id || Settings.DeviceOwner != owner)
        {
            Settings.DeviceId = id; Settings.DeviceOwner = owner;
            SaveSettings();
        }
    }

    /// <summary>After a game: reads the user's save and state counts again (progress may just have been uploaded) and tells the screens.</summary>
    public async Task RefreshSaveCountsAsync()
    {
        if (Client is not { } client) return;
        try
        {
            using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(10)))
            {
                await Library.RefreshSaveCountsAsync(client, cts.Token);
                StatsChanged?.Invoke();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { /* the counts are corrected at the next sync */ }
    }

    public void NotifyStatsChanged() => StatsChanged?.Invoke();

    public void SaveSettings() => _store.Save(Settings);
}
