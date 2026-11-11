using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Storage;

namespace RommFrontend.App.Services;

/// <summary>Composition root: one instance for the app's lifetime.</summary>
public sealed class AppServices
{
    private readonly SettingsStore _store;

    public AppSettings Settings { get; }
    public AppPaths Paths { get; }
    public LibraryService Library { get; }
    public CacheService Cache { get; }
    public EmulatorManager Emulators { get; }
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
        if (string.IsNullOrEmpty(settings.DeviceId)) { settings.DeviceId = Guid.NewGuid().ToString(); store.Save(settings); }
        Stats = new StatsService(paths.StatsOutboxFile, settings.DeviceId);
        Cache = new CacheService(paths, () => Client);
        Emulators = new EmulatorManager(paths, settings);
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
            await Stats.FlushAsync(client, CancellationToken.None);
            if (await Library.RefreshPlaytimeAsync(client, CancellationToken.None)) StatsChanged?.Invoke();
        }
        catch (Exception) { /* stats are best-effort; the outbox keeps anything unsent */ }
    }

    public void NotifyStatsChanged() => StatsChanged?.Invoke();

    public void SaveSettings() => _store.Save(Settings);
}
