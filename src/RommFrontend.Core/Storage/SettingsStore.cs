using RommFrontend.Core.Json;
using System.Text.Json;

namespace RommFrontend.Core.Storage;

/// <summary>Reads and writes the settings file (and the file of settings every account shares), keeping the secret protected.</summary>
public sealed class SettingsStore
{
    private readonly string _file;
    private readonly string? _globalFile;

    /// <param name="file">The account's settings file.</param>
    /// <param name="globalFile">Where the settings every account shares are kept (none: they stay in <paramref name="file"/>).</param>
    public SettingsStore(string file, string? globalFile = null)
    {
        _file = file;
        _globalFile = globalFile;
    }

    /// <summary>Default location of the bootstrap settings file (before a DataRoot override is known).</summary>
    public static string DefaultFile => new AppPaths().SettingsFile;

    public AppSettings Load()
    {
        AppSettings settings = new();
        try
        {
            if (File.Exists(_file)) settings = CoreJson.DeserializeIndented<AppSettings>(File.ReadAllText(_file)) ?? new();
        }
        catch (JsonException) { }

        try
        {
            if (_globalFile is not null && File.Exists(_globalFile) && CoreJson.DeserializeIndented<GlobalSettings>(File.ReadAllText(_globalFile)) is { } g)
            {
                settings.Fullscreen = g.Fullscreen;
                settings.WindowWidth = g.WindowWidth;
                settings.WindowHeight = g.WindowHeight;
                settings.CheckForUpdates = g.CheckForUpdates;
                settings.ReportsUrl = g.ReportsUrl;
                settings.IgnoredUpdateVersion = g.IgnoredUpdateVersion;
                settings.UpdateRemindAfter = g.UpdateRemindAfter;
                settings.EmulatorsCheckedAt = g.EmulatorsCheckedAt;
                settings.AppliedConfigOptions = g.AppliedConfigOptions;
                settings.ControllerChoices = g.ControllerChoices;
                settings.KnownControllers = g.KnownControllers;
                settings.ControllerToggles = g.ControllerToggles;
            }
        }
        catch (JsonException) { }
        return settings;
    }

    public void Save(AppSettings settings)
    {
        Write(_file, CoreJson.SerializeIndented(settings));
        if (_globalFile is null) return;
        Write(_globalFile, CoreJson.SerializeIndented(new GlobalSettings
        {
            Fullscreen = settings.Fullscreen,
            WindowWidth = settings.WindowWidth,
            WindowHeight = settings.WindowHeight,
            CheckForUpdates = settings.CheckForUpdates,
            ReportsUrl = settings.ReportsUrl,
            IgnoredUpdateVersion = settings.IgnoredUpdateVersion,
            UpdateRemindAfter = settings.UpdateRemindAfter,
            EmulatorsCheckedAt = settings.EmulatorsCheckedAt,
            AppliedConfigOptions = settings.AppliedConfigOptions,
            ControllerChoices = settings.ControllerChoices,
            KnownControllers = settings.KnownControllers,
            ControllerToggles = settings.ControllerToggles,
        }));
    }

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string tmp = file + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, file, overwrite: true);
    }
}
