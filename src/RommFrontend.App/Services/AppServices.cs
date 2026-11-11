using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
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
    public RommApiClient? Client { get; private set; }

    private AppServices(SettingsStore store, AppSettings settings, AppPaths paths)
    {
        _store = store;
        Settings = settings;
        Paths = paths;
        Library = new LibraryService(paths);
        History = new PlayHistory(paths.HistoryFile);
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

    public void SaveSettings() => _store.Save(Settings);
}
