using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RommFrontend.Core.Storage;

public sealed class AppSettings
{
    public string ServerUrl { get; set; } = "";
    public string Username { get; set; } = "";
    /// <summary>The password or API token, protected at rest (see <see cref="SecretProtector"/>).</summary>
    public string? ProtectedSecret { get; set; }
    /// <summary>True when the secret is a RomM client API token rather than a password.</summary>
    public bool SecretIsToken { get; set; }
    public bool Fullscreen { get; set; } = true;
    /// <summary>The size of the window when it is not fullscreen (0: not set yet, so the built-in size).</summary>
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool AutoSyncOnStart { get; set; } = true;
    /// <summary>Play a game's soundtrack automatically when it is selected (and stop when you move to another game).</summary>
    public bool AutoplaySoundtrack { get; set; } = true;
    /// <summary>Show the game being played (and the emulator) on the Discord profile. Off unless turned on, per account.</summary>
    public bool DiscordPresence { get; set; }
    /// <summary>Optional: a Discord application id to show the game under, instead of the one built in.</summary>
    public string DiscordApplicationId { get; set; } = "";
    /// <summary>Optional: the name to use as your gamer tag in emulators that need one. Empty = your RomM username.</summary>
    public string Gamertag { get; set; } = "";
    /// <summary>The RomM username the server reports for the logged-in account (an API key has none of its own to type in).</summary>
    public string ServerUser { get; set; } = "";
    /// <summary>This computer's entry in the server's device list (issued by the server for the logged-in user).</summary>
    public string DeviceId { get; set; } = "";
    /// <summary>The server (and user) <see cref="DeviceId"/> was issued by; a different one means registering again.</summary>
    public string DeviceOwner { get; set; } = "";
    /// <summary>Look for a newer version of the app when it starts (in the background).</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>
    /// Where error reports, feedback and problem reports go (a web address, https, or http to this computer). Empty: the built-in
    /// address. "off" turns reporting off: the app then offers no way to send a report.
    /// </summary>
    public string ReportsUrl { get; set; } = "";
    /// <summary>The version the player chose to ignore: it is not offered again by the start-up check (a newer one is).</summary>
    public string IgnoredUpdateVersion { get; set; } = "";
    /// <summary>"Remind me later": no update is offered at start-up before this time.</summary>
    public DateTimeOffset? UpdateRemindAfter { get; set; }
    /// <summary>Whether the platforms whose default RetroArch core changed have been looked at, so an installed former default was kept (see <c>EmulatorManager.KeepFormerDefaults</c>).</summary>
    public bool FormerCoreDefaultsKept { get; set; }
    /// <summary>When the start-up check last looked for newer emulators; it looks again a week later.</summary>
    public DateTimeOffset? EmulatorsCheckedAt { get; set; }
    /// <summary>Overrides the default data root; null = "data" folder next to the executable.</summary>
    public string? DataRoot { get; set; }
    /// <summary>Extra args per emulator id, e.g. "retroarch" -> "--verbose".</summary>
    public Dictionary<string, string> ExtraArgs { get; set; } = new();
    /// <summary>The extra command-line arguments the player added for an emulator (empty = none).</summary>
    public string ExtraArgsFor(string emulatorId) => ExtraArgs.TryGetValue(emulatorId, out string? v) ? v.Trim() : "";

    /// <summary>Sets an emulator's extra arguments; empty text removes them.</summary>
    public void SetExtraArgs(string emulatorId, string? text)
    {
        string clean = TidyArguments(text);
        if (clean.Length == 0) ExtraArgs.Remove(emulatorId);
        else ExtraArgs[emulatorId] = clean;
    }

    /// <summary>"platform|emulator|option" -> the id of the choice made for every game on that platform. Missing = nothing chosen.</summary>
    public Dictionary<string, string> OptionsByPlatform { get; set; } = new();
    /// <summary>"romId|emulator|option" -> the choice made for that game alone, which beats its platform's. Missing = follow the platform.</summary>
    public Dictionary<string, string> OptionsByGame { get; set; } = new();
    /// <summary>"emulator|option" -> the choice the app last wrote into that emulator's settings file, so it can be put back to the default when no game asks for it.</summary>
    public Dictionary<string, string> AppliedConfigOptions { get; set; } = new();
    /// <summary>"platform|emulator" -> text arguments for every game on that platform.</summary>
    public Dictionary<string, string> ExtraArgsByPlatform { get; set; } = new();
    /// <summary>"romId|emulator" -> text arguments for that game alone (added after the platform's).</summary>
    public Dictionary<string, string> ExtraArgsByGame { get; set; } = new();

    private static string OptionKeyPlatform(string platformSlug, string emulatorId, string optionId) => $"{PlatformKey(platformSlug)}|{emulatorId}|{optionId}";
    private static string OptionKeyGame(int romId, string emulatorId, string optionId) => $"{romId}|{emulatorId}|{optionId}";

    private static void StoreText(Dictionary<string, string> into, string key, string? text)
    {
        string clean = TidyArguments(text);
        if (clean.Length == 0) into.Remove(key); else into[key] = clean;
    }

    /// <summary>
    /// Single spaces between arguments, nothing at either end. Text inside double quotes (an argument that contains spaces, such as
    /// a path) is kept exactly as typed.
    /// </summary>
    public static string TidyArguments(string? text)
    {
        List<string> tokens = new();
        StringBuilder current = new();
        bool quoted = false;
        foreach (char c in text ?? "")
        {
            if (c == '"') { quoted = !quoted; current.Append(c); }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
            }
            else current.Append(c is '\r' or '\n' or '\t' ? ' ' : c);   // a line break inside quotes is just a space
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return string.Join(' ', tokens);
    }

    public string? OptionForPlatform(string platformSlug, string emulatorId, string optionId) =>
        OptionsByPlatform.TryGetValue(OptionKeyPlatform(platformSlug, emulatorId, optionId), out string? v) ? v : null;
    public string? OptionForGame(int romId, string emulatorId, string optionId) =>
        OptionsByGame.TryGetValue(OptionKeyGame(romId, emulatorId, optionId), out string? v) ? v : null;

    /// <summary>Stores a choice for a platform; null removes it (back to the emulator's own setting).</summary>
    public void SetOptionForPlatform(string platformSlug, string emulatorId, string optionId, string? value)
    {
        string key = OptionKeyPlatform(platformSlug, emulatorId, optionId);
        if (string.IsNullOrEmpty(value)) OptionsByPlatform.Remove(key); else OptionsByPlatform[key] = value;
    }

    /// <summary>Stores a choice for one game; null removes it (back to following the platform).</summary>
    public void SetOptionForGame(int romId, string emulatorId, string optionId, string? value)
    {
        string key = OptionKeyGame(romId, emulatorId, optionId);
        if (string.IsNullOrEmpty(value)) OptionsByGame.Remove(key); else OptionsByGame[key] = value;
    }

    public string ExtraArgsForPlatform(string platformSlug, string emulatorId) =>
        ExtraArgsByPlatform.TryGetValue($"{PlatformKey(platformSlug)}|{emulatorId}", out string? v) ? v : "";
    public string ExtraArgsForGame(int romId, string emulatorId) =>
        ExtraArgsByGame.TryGetValue($"{romId}|{emulatorId}", out string? v) ? v : "";
    public void SetExtraArgsForPlatform(string platformSlug, string emulatorId, string? text) => StoreText(ExtraArgsByPlatform, $"{PlatformKey(platformSlug)}|{emulatorId}", text);
    public void SetExtraArgsForGame(int romId, string emulatorId, string? text) => StoreText(ExtraArgsByGame, $"{romId}|{emulatorId}", text);

    /// <summary>"pad|platform|slot" -> the gamepad control the player chose for that control of the platform's controller (a <see cref="Controllers.PadControl"/> name). Missing = the default.</summary>
    public Dictionary<string, string> ControllerChoices { get; set; } = new();
    /// <summary>Pad key -> its name, for every pad the player has set up or looked at, so the screen can list pads that are not plugged in.</summary>
    public Dictionary<string, string> KnownControllers { get; set; } = new();


    /// <summary>"pad|platform|switch" -> "On": the switches of a platform's controller that the player has turned on (an inverted stick). Missing = off.</summary>
    public Dictionary<string, string> ControllerToggles { get; set; } = new();

    public bool ControllerToggle(string padKey, string platformSlug, string toggleId) =>
        ControllerToggles.ContainsKey(ControllerKey(padKey, platformSlug, toggleId));

    public void SetControllerToggle(string padKey, string padName, string platformSlug, string toggleId, bool on)
    {
        string key = ControllerKey(padKey, platformSlug, toggleId);
        if (!on) { ControllerToggles.Remove(key); return; }
        ControllerToggles[key] = "On";
        KnownControllers[padKey] = padName;
    }

    /// <summary>Platform -> "Custom" when the app sets up the controller for that platform's emulator. Missing = the emulator's own (but see <see cref="ControllerModeFor"/>).</summary>
    public Dictionary<string, string> ControllerModes { get; set; } = new();

    /// <summary>Platforms whose first game already showed the note about the emulator's own controls.</summary>
    public List<string> ControllerHintShown { get; set; } = new();

    /// <summary>
    /// Who sets the controller up for a platform. A platform the player has already remapped (before there was a choice) stays Custom, so
    /// nothing they set up is thrown away; everything else starts with the emulator's own.
    /// </summary>
    public Controllers.ControllerMode ControllerModeFor(string platformSlug)
    {
        string key = PlatformKey(platformSlug);
        if (ControllerModes.TryGetValue(key, out string? stored)) return stored == nameof(Controllers.ControllerMode.Custom) ? Controllers.ControllerMode.Custom : Controllers.ControllerMode.EmulatorOwn;
        string marker = "|" + key + "|";
        return ControllerChoices.Keys.Concat(ControllerToggles.Keys).Any(k => k.Contains(marker, StringComparison.Ordinal))
            ? Controllers.ControllerMode.Custom : Controllers.ControllerMode.EmulatorOwn;
    }

    public void SetControllerMode(string platformSlug, Controllers.ControllerMode mode) =>
        ControllerModes[PlatformKey(platformSlug)] = mode.ToString();

    public bool ControllerHintSeen(string platformSlug) => ControllerHintShown.Contains(PlatformKey(platformSlug));

    public void MarkControllerHintSeen(string platformSlug)
    {
        if (!ControllerHintSeen(platformSlug)) ControllerHintShown.Add(PlatformKey(platformSlug));
    }

    /// <summary>How buttons are drawn on screen for this account: "Xbox", "PlayStation" or "Nintendo". Empty is Automatic, which follows the controller used last.</summary>
    public string ButtonStyle { get; set; } = "";

    /// <summary>The style the player chose, or null for Automatic.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Input.InputSource? ButtonStyleChoice =>
        Enum.TryParse<Input.InputSource>(ButtonStyle, out InputSource style) && style is Input.InputSource.Xbox or Input.InputSource.PlayStation or Input.InputSource.Nintendo ? style : null;

    private static string ControllerKey(string padKey, string platformSlug, string slotId) => $"{padKey}|{PlatformKey(platformSlug)}|{slotId}";

    public Controllers.PadControl? ControllerChoice(string padKey, string platformSlug, string slotId) =>
        ControllerChoices.TryGetValue(ControllerKey(padKey, platformSlug, slotId), out string? v) && Enum.TryParse<Controllers.PadControl>(v, out PadControl c) ? c : null;

    /// <summary>Stores the control chosen for a slot; null removes the choice (back to the default).</summary>
    public void SetControllerChoice(string padKey, string padName, string platformSlug, string slotId, Controllers.PadControl? control)
    {
        string key = ControllerKey(padKey, platformSlug, slotId);
        if (control is null) { ControllerChoices.Remove(key); return; }
        ControllerChoices[key] = control.Value.ToString();
        KnownControllers[padKey] = padName;
    }

    /// <summary>Removes every choice for this pad on this platform.</summary>
    public void ClearControllerChoices(string padKey, string platformSlug)
    {
        string prefix = $"{padKey}|{PlatformKey(platformSlug)}|";
        foreach (string? key in ControllerChoices.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) ControllerChoices.Remove(key);
        foreach (string? key in ControllerToggles.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) ControllerToggles.Remove(key);
    }

    /// <summary>Platform slug -> the emulator chosen for every game there ("dolphin", or "retroarch/picodrive_libretro" for a RetroArch core).</summary>
    public Dictionary<string, string> EmulatorOverrides { get; set; } = new();
    /// <summary>RomM game id -> the emulator chosen for that game alone (same form), which beats its platform's.</summary>
    public Dictionary<string, string> EmulatorByGame { get; set; } = new();

    public string? EmulatorForPlatform(string platformSlug) => EmulatorOverrides.TryGetValue(platformSlug, out string? v) ? v : null;
    public string? EmulatorForGame(int romId) => EmulatorByGame.TryGetValue(romId.ToString(), out string? v) ? v : null;

    /// <summary>Stores the emulator for a platform; null removes it (back to the default).</summary>
    public void SetEmulatorForPlatform(string platformSlug, string? choice)
    {
        if (string.IsNullOrEmpty(choice)) EmulatorOverrides.Remove(platformSlug); else EmulatorOverrides[platformSlug] = choice;
    }

    /// <summary>Stores the emulator for one game; null removes it (back to following the platform).</summary>
    public void SetEmulatorForGame(int romId, string? choice)
    {
        if (string.IsNullOrEmpty(choice)) EmulatorByGame.Remove(romId.ToString()); else EmulatorByGame[romId.ToString()] = choice;
    }
    /// <summary>RomM game id -> how that Wii game's pointer is driven (a <see cref="Emulators.WiiPointerMode"/> name). Missing = the right stick.</summary>
    public Dictionary<string, string> WiiPointer { get; set; } = new();

    /// <summary>Canonical platform name -> "On" or "Off": whether resume points are used for that platform's games. Missing = the default.</summary>
    public Dictionary<string, string> ResumeByPlatform { get; set; } = new();
    /// <summary>RomM game id -> "On" or "Off": this game's own choice, which beats its platform's. Missing = follow the platform.</summary>
    public Dictionary<string, string> ResumeByGame { get; set; } = new();

    private static Emulators.ResumeChoice ParseChoice(Dictionary<string, string> from, string key) =>
        from.TryGetValue(key, out string? value) && Enum.TryParse<Emulators.ResumeChoice>(value, true, out ResumeChoice choice) && Enum.IsDefined(choice)
            ? choice
            : Emulators.ResumeChoice.Default;

    private static void StoreChoice(Dictionary<string, string> into, string key, Emulators.ResumeChoice choice)
    {
        if (choice == Emulators.ResumeChoice.Default) into.Remove(key);   // the default needs no entry
        else into[key] = choice.ToString();
    }

    private static string PlatformKey(string platformSlug) => Emulators.PlatformCatalog.Canonical(platformSlug);

    public Emulators.ResumeChoice ResumeForGame(int romId) => ParseChoice(ResumeByGame, romId.ToString());
    public Emulators.ResumeChoice ResumeForPlatform(string platformSlug) => ParseChoice(ResumeByPlatform, PlatformKey(platformSlug));
    public void SetResumeForGame(int romId, Emulators.ResumeChoice choice) => StoreChoice(ResumeByGame, romId.ToString(), choice);
    public void SetResumeForPlatform(string platformSlug, Emulators.ResumeChoice choice) => StoreChoice(ResumeByPlatform, PlatformKey(platformSlug), choice);

    public Emulators.WiiPointerMode WiiPointerFor(int romId) =>
        WiiPointer.TryGetValue(romId.ToString(), out string? value) && Enum.TryParse<Emulators.WiiPointerMode>(value, true, out WiiPointerMode mode) && Enum.IsDefined(mode)
            ? mode
            : Emulators.WiiPointerMode.RightStick;

    public void SetWiiPointer(int romId, Emulators.WiiPointerMode mode)
    {
        if (mode == Emulators.WiiPointerMode.RightStick) WiiPointer.Remove(romId.ToString());   // the default needs no entry
        else WiiPointer[romId.ToString()] = mode.ToString();
    }

    /// <summary>The name emulators should use for the player: your override, else the server's username, else the login name.</summary>
    public string PlayerName => !string.IsNullOrWhiteSpace(Gamertag) ? Gamertag : !string.IsNullOrWhiteSpace(ServerUser) ? ServerUser : Username;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServerUrl) && ProtectedSecret != null;

    public string? GetSecret() => ProtectedSecret is null ? null : SecretProtector.Unprotect(ProtectedSecret);

    public void SetSecret(string secret) => ProtectedSecret = SecretProtector.Protect(secret);
}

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
