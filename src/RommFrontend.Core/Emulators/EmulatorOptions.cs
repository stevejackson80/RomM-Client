using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>One value written into the emulator's settings file (see <see cref="OptionChoice.Config"/>).</summary>
/// <param name="Section">The section (or top-level key) the setting lives under; empty for a file without sections.</param>
public sealed record ConfigWrite(string Section, string Key, string Value);

/// <summary>One way an option can be set: the command-line arguments it adds and/or the values it writes into the emulator's settings file.</summary>
/// <param name="Value">The short id stored in the settings ("on", "2x", ...).</param>
/// <param name="Label">What the player sees.</param>
/// <param name="Arguments">What is added to the emulator's command line (may be empty).</param>
/// <param name="WindowsOnly">The choice only exists on Windows (for example the Direct3D video backends).</param>
/// <param name="Config">Values written into the emulator's settings file before it starts (for settings that have no command-line switch).</param>
public sealed record OptionChoice(string Value, string Label, string Arguments, bool WindowsOnly = false, IReadOnlyList<ConfigWrite>? Config = null);

/// <summary>
/// A setting the player can change without knowing the emulator's command line: an on/off switch or a list of values.
/// Nothing chosen means "leave it to the emulator" (or to the level above: a game follows its platform).
/// </summary>
/// <param name="DefaultValue">The choice that is the emulator's own default, so the player can be told what "default" means; null when it isn't known or depends on the computer.</param>
public sealed record EmulatorOption(string Id, string Label, string Description, IReadOnlyList<OptionChoice> Choices, string? DefaultValue = null)
{
    /// <summary>An on/off option.</summary>
    public static EmulatorOption Switch(string id, string label, string description, string onArguments, string offArguments, string? defaultValue = null) =>
        new(id, label, description, [new("on", "On", onArguments), new("off", "Off", offArguments)], defaultValue);

    /// <summary>An on/off option that is a value in the emulator's settings file.</summary>
    public static EmulatorOption ConfigSwitch(string id, string label, string description, string section, string key, string onValue, string offValue, string? defaultValue = null) =>
        new(id, label, description,
            [new("on", "On", "", Config: [new(section, key, onValue)]), new("off", "Off", "", Config: [new(section, key, offValue)])], defaultValue);

    /// <summary>True when choosing a value changes the emulator's settings file (so it has to be put back when the choice is removed).</summary>
    public bool IsConfigOption => Choices.Any(c => c.Config is { Count: > 0 });

    /// <summary>The emulator's own default, when it is known and offered on this system.</summary>
    public OptionChoice? DefaultChoice(EmulatorHost host) => Find(DefaultValue, host);

    public bool IsSwitch => Choices.Count == 2 && Choices[0].Value == "on" && Choices[1].Value == "off";

    public IReadOnlyList<OptionChoice> ChoicesFor(EmulatorHost host) => Choices.Where(c => !c.WindowsOnly || !host.IsLinux).ToList();

    /// <summary>The choice stored under this id, or null when there is none (or it no longer exists, or isn't offered on this system).</summary>
    public OptionChoice? Find(string? value, EmulatorHost host) =>
        string.IsNullOrEmpty(value) ? null : ChoicesFor(host).FirstOrDefault(c => c.Value == value);
}

/// <summary>Where an option's value came from.</summary>
public enum OptionSource { Default, Platform, Game }

/// <summary>An option as it stands for one game (or, with no game, for a platform).</summary>
/// <param name="Effective">What will be used, or null to leave it to the emulator.</param>
/// <param name="Source">Which level decided it.</param>
/// <param name="PlatformChoice">What the platform alone says (null = nothing).</param>
/// <param name="GameChoice">The game's own choice (null = it follows the platform).</param>
/// <param name="DefaultChoice">The emulator's own default, when known.</param>
public sealed record ResolvedOption(EmulatorOption Option, OptionChoice? Effective, OptionSource Source, OptionChoice? PlatformChoice, OptionChoice? GameChoice, OptionChoice? DefaultChoice = null);

public static class EmulatorOptionPolicy
{
    /// <summary>
    /// Every option the emulator offers, with its value for this game: the game's own choice wins, then the platform's, and
    /// otherwise nothing is passed. Pass <paramref name="romId"/> 0 or less for the platform alone.
    /// </summary>
    public static IReadOnlyList<ResolvedOption> Resolve(AppSettings settings, EmulatorDefinition emulator, EmulatorHost host, string platformSlug, int romId)
    {
        List<ResolvedOption> result = new();
        foreach (EmulatorOption option in emulator.Options)
        {
            OptionChoice? platform = option.Find(settings.OptionForPlatform(platformSlug, emulator.Id, option.Id), host);
            OptionChoice? game = romId > 0 ? option.Find(settings.OptionForGame(romId, emulator.Id, option.Id), host) : null;
            OptionChoice? effective = game ?? platform;
            result.Add(new(option, effective, game is not null ? OptionSource.Game : platform is not null ? OptionSource.Platform : OptionSource.Default, platform, game, option.DefaultChoice(host)));
        }
        return result;
    }

    /// <summary>
    /// The arguments the player's settings add: the chosen options (in the order the emulator lists them), then the text
    /// arguments for the whole emulator, for the platform and for the game, so a later one can override an earlier one.
    /// </summary>
    public static string BuildArguments(AppSettings settings, EmulatorDefinition emulator, EmulatorHost host, string platformSlug, int romId)
    {
        List<string> parts = new();
        foreach (ResolvedOption r in Resolve(settings, emulator, host, platformSlug, romId))
            if (r.Effective is { Arguments.Length: > 0 } c) parts.Add(c.Arguments);
        parts.Add(settings.ExtraArgsFor(emulator.Id));                                   // the settings file's emulator-wide text
        parts.Add(settings.ExtraArgsForPlatform(platformSlug, emulator.Id));
        if (romId > 0) parts.Add(settings.ExtraArgsForGame(romId, emulator.Id));
        return string.Join(' ', parts.Where(p => p.Length > 0));
    }
}
