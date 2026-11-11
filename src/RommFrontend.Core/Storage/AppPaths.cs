namespace RommFrontend.Core.Storage;

/// <summary>All on-disk locations. Root is overridable (settings / tests).</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = root ?? DefaultRoot;
    }

    /// <summary>"data" folder next to the executable, so the whole install is portable and wipeable.</summary>
    public static string DefaultRoot => Path.Combine(AppContext.BaseDirectory, "data");

    public string Root { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string LibraryFile => Path.Combine(Root, "library.json");
    public string HistoryFile => Path.Combine(Root, "history.json");
    public string StatsOutboxFile => Path.Combine(Root, "stats-outbox.json");
    public string Covers => Path.Combine(Root, "covers");
    public string Roms => Path.Combine(Root, "cache", "roms");
    public string Bios => Path.Combine(Root, "cache", "bios");
    public string Audio => Path.Combine(Root, "cache", "audio");
    public string Emulators => Path.Combine(Root, "emulators");
    public string Downloads => Path.Combine(Root, "tmp");
    public string Logs => Path.Combine(Root, "logs");

    public void EnsureCreated()
    {
        foreach (var d in new[] { Root, Covers, Roms, Bios, Audio, Emulators, Downloads, Logs })
            Directory.CreateDirectory(d);
    }

    public static string Safe(string name)
    {
        return new string(name.Select(c => RommFrontend.Core.Emulators.EmulatorSaves.IsUnsafeInFileName(c) ? '_' : c).ToArray());
    }
}
