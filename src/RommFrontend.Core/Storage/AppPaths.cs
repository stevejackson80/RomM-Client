namespace RommFrontend.Core.Storage;

/// <summary>All on-disk locations. Root is overridable (settings / tests).</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = root ?? DefaultRoot;
        ServerRoot = Root;
        SharedRoot = Root;
    }

    /// <summary>
    /// Paths for one account. <paramref name="accountRoot"/> holds what is the account's own (its settings, library, play
    /// history and save records, and its local saves); <paramref name="serverRoot"/> what any account on the same server can
    /// share (downloaded games, firmware, soundtracks, covers); <paramref name="sharedRoot"/> what every account shares
    /// (the emulators themselves, the logs, temporary downloads).
    /// </summary>
    public AppPaths(string accountRoot, string serverRoot, string sharedRoot)
    {
        Root = accountRoot;
        ServerRoot = serverRoot;
        SharedRoot = sharedRoot;
    }

    /// <summary>The marker file an installer puts next to the executable for a normal (not portable) install.</summary>
    public const string InstalledMarker = "installed.marker";

    /// <summary>Overrides every other choice of data folder (a custom location, scripts, tests).</summary>
    public const string DataDirVariable = "ROMM_DATA_DIR";

    /// <summary>
    /// Where the data lives: the <c>ROMM_DATA_DIR</c> folder if set; otherwise the per-user data folder
    /// (<c>%LOCALAPPDATA%\RomM-Client</c> on Windows, <c>~/.local/share/RomM-Client</c> on Linux) when an installer left
    /// <see cref="InstalledMarker"/> next to the executable; otherwise a "data" folder next to the executable, so a portable
    /// copy (and a build run from source) keeps everything beside it and can be wiped by deleting the folder.
    /// </summary>
    public static string DefaultRoot => ResolveRoot(AppContext.BaseDirectory, Environment.GetEnvironmentVariable,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>The rules behind <see cref="DefaultRoot"/>, with the inputs passed in so they can be tested.</summary>
    public static string ResolveRoot(string baseDirectory, Func<string, string?> getEnvironmentVariable, string localAppData)
    {
        string? overridden = getEnvironmentVariable(DataDirVariable);
        if (!string.IsNullOrWhiteSpace(overridden)) return Path.GetFullPath(overridden);

        if (File.Exists(Path.Combine(baseDirectory, InstalledMarker)))
        {
            // LocalApplicationData is %LOCALAPPDATA% on Windows and XDG_DATA_HOME (default ~/.local/share) on Linux.
            if (!string.IsNullOrWhiteSpace(localAppData)) return Path.Combine(localAppData, "RomM-Client");
        }
        return Path.Combine(baseDirectory, "data");
    }

    /// <summary>The account's own data folder (for a single-account setup, everything lives here).</summary>
    public string Root { get; }
    /// <summary>Downloads that belong to the server rather than to one account.</summary>
    public string ServerRoot { get; }
    /// <summary>What every account shares: the emulators, logs and temporary files.</summary>
    public string SharedRoot { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string LibraryFile => Path.Combine(Root, "library.json");
    public string HistoryFile => Path.Combine(Root, "history.json");
    public string StatsOutboxFile => Path.Combine(Root, "stats-outbox.json");
    public string Covers => Path.Combine(ServerRoot, "covers");
    public string Roms => Path.Combine(ServerRoot, "cache", "roms");
    public string Bios => Path.Combine(ServerRoot, "cache", "bios");
    public string Audio => Path.Combine(ServerRoot, "cache", "audio");
    public string Emulators => Path.Combine(SharedRoot, "emulators");
    public string Downloads => Path.Combine(SharedRoot, "tmp");
    public string Logs => Path.Combine(SharedRoot, "logs");
    /// <summary>The account's profile picture, saved from the server.</summary>
    public string AvatarFile => Path.Combine(Root, "avatar.img");
    /// <summary>Emulator-held saves of this account that were set aside while another account played (see SharedSaveGuard).</summary>
    public string Parked => Path.Combine(Root, "parked");

    public void EnsureCreated()
    {
        foreach (string? d in new[] { Root, Covers, Roms, Bios, Audio, Emulators, Downloads, Logs })
            Directory.CreateDirectory(d);
    }

    public static string Safe(string name)
    {
        return new string(name.Select(c => RommFrontend.Core.Emulators.EmulatorSaves.IsUnsafeInFileName(c) ? '_' : c).ToArray());
    }
}
