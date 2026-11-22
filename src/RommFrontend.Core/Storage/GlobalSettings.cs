namespace RommFrontend.Core.Storage;

/// <summary>The settings that are about the app and the shared emulators rather than one account, so every account sees the same.</summary>
public sealed class GlobalSettings
{
    public bool Fullscreen { get; set; } = true;
    /// <summary>The size of the window when it is not fullscreen (0: not set yet, so the built-in size).</summary>
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool CheckForUpdates { get; set; } = true;
    public string ReportsUrl { get; set; } = "";
    public string IgnoredUpdateVersion { get; set; } = "";
    public DateTimeOffset? UpdateRemindAfter { get; set; }
    public DateTimeOffset? EmulatorsCheckedAt { get; set; }
    /// <summary>What the app last wrote into the (shared) emulators' own settings files.</summary>
    public Dictionary<string, string> AppliedConfigOptions { get; set; } = new();
    /// <summary>How each gamepad is set up for each platform: the pad belongs to the computer, so every account shares it.</summary>
    public Dictionary<string, string> ControllerChoices { get; set; } = new();
    public Dictionary<string, string> KnownControllers { get; set; } = new();
    public Dictionary<string, string> ControllerToggles { get; set; } = new();
}
