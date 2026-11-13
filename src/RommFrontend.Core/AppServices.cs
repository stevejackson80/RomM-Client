using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core;

/// <summary>Composition root: one instance for the app's lifetime.</summary>
public sealed class AppServices
{
    private readonly SettingsStore _store;

    public AppSettings Settings { get; }
    public AppPaths Paths { get; }
    public LibraryService Library { get; }
    public CacheService Cache { get; }
    public EmulatorManager Emulators { get; }
    public SaveSyncService Saves { get; }
    public PlayHistory History { get; }
    public StatsService Stats { get; }
    public RommApiClient? Client { get; private set; }

    private AppServices(SettingsStore store, AppSettings settings, AppPaths paths)
    {
        _store = store;
        Settings = settings;
        Paths = paths;
        Library = new LibraryService(paths);
        History = new PlayHistory(paths.HistoryFile);
        Stats = new StatsService(paths.StatsOutboxFile, () => string.IsNullOrEmpty(Settings.DeviceId) ? null : Settings.DeviceId);
        Cache = new CacheService(paths, () => Client);
        Emulators = new EmulatorManager(paths, settings, null, () => _store.Save(settings));
        Saves = new SaveSyncService(paths, () => Client, () => string.IsNullOrEmpty(Settings.DeviceId) ? null : Settings.DeviceId);
    }

    public static AppServices Create()
    {
        var store = new SettingsStore(SettingsStore.DefaultFile);
        var settings = store.Load();
        var paths = new AppPaths(string.IsNullOrWhiteSpace(settings.DataRoot) ? null : settings.DataRoot);
        paths.EnsureCreated();
        var svc = new AppServices(store, settings, paths);
        svc.Library.LoadCached();
        if (settings.IsConfigured) svc.Connect();
        return svc;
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
        var rom = Library.Current?.AllRoms.FirstOrDefault(r => r.Id == romId);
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
        var client = Client;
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
        var key = client.BaseUrl + "|" + Settings.Username + "|" + Settings.ProtectedSecret?.Length;
        if (_userCheckedFor == key) return;
        if (await client.GetCurrentUsernameAsync() is not { Length: > 0 } name) return; // offline: keep what we knew
        _userCheckedFor = key;
        if (Settings.ServerUser != name) { Settings.ServerUser = name; SaveSettings(); }
    }

    private string? _deviceCheckedFor;

    /// <summary>Registers this computer with the server (once per connection) so play sessions are filed under it.</summary>
    public async Task EnsureDeviceAsync(RommApiClient client)
    {
        var owner = $"{client.BaseUrl}|{Settings.Username}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Settings.ProtectedSecret ?? "")))[..12]}";
        if (_deviceCheckedFor == owner) return;
        var saved = Settings.DeviceOwner == owner ? Settings.DeviceId : null; // issued to a different server or login: don't reuse
        var version = typeof(AppServices).Assembly.GetName().Version?.ToString(3);
        var id = await StatsService.EnsureDeviceAsync(client, saved, DeviceRegistration.ForThisComputer(version), CancellationToken.None);
        if (id is null) return; // couldn't reach the server; try again next time
        _deviceCheckedFor = owner;
        if (Settings.DeviceId != id || Settings.DeviceOwner != owner)
        {
            Settings.DeviceId = id; Settings.DeviceOwner = owner;
            SaveSettings();
        }
    }

    public void NotifyStatsChanged() => StatsChanged?.Invoke();

    public void SaveSettings() => _store.Save(Settings);
}
