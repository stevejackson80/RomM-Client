using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>One way an option can be set, and the command-line arguments that gives the emulator.</summary>
/// <param name="Value">The short id stored in the settings ("on", "2x", ...).</param>
/// <param name="Label">What the player sees.</param>
/// <param name="Arguments">What is added to the emulator's command line (may be empty).</param>
/// <param name="WindowsOnly">The choice only exists on Windows (for example the Direct3D video backends).</param>
public sealed record OptionChoice(string Value, string Label, string Arguments, bool WindowsOnly = false);

/// <summary>
/// A setting the player can change without knowing the emulator's command line: an on/off switch or a list of values.
/// Nothing chosen means "leave it to the emulator" (or to the level above: a game follows its platform).
/// </summary>
public sealed record EmulatorOption(string Id, string Label, string Description, IReadOnlyList<OptionChoice> Choices)
{
    /// <summary>An on/off option.</summary>
    public static EmulatorOption Switch(string id, string label, string description, string onArguments, string offArguments) =>
        new(id, label, description, [new("on", "On", onArguments), new("off", "Off", offArguments)]);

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
public sealed record ResolvedOption(EmulatorOption Option, OptionChoice? Effective, OptionSource Source, OptionChoice? PlatformChoice, OptionChoice? GameChoice);

public static class EmulatorOptionPolicy
{
    /// <summary>
    /// Every option the emulator offers, with its value for this game: the game's own choice wins, then the platform's, and
    /// otherwise nothing is passed. Pass <paramref name="romId"/> 0 or less for the platform alone.
    /// </summary>
    public static IReadOnlyList<ResolvedOption> Resolve(AppSettings settings, EmulatorDefinition emulator, EmulatorHost host, string platformSlug, int romId)
    {
        var result = new List<ResolvedOption>();
        foreach (var option in emulator.Options)
        {
            var platform = option.Find(settings.OptionForPlatform(platformSlug, emulator.Id, option.Id), host);
            var game = romId > 0 ? option.Find(settings.OptionForGame(romId, emulator.Id, option.Id), host) : null;
            var effective = game ?? platform;
            result.Add(new(option, effective, game is not null ? OptionSource.Game : platform is not null ? OptionSource.Platform : OptionSource.Default, platform, game));
        }
        return result;
    }

    /// <summary>
    /// The arguments the player's settings add: the chosen options (in the order the emulator lists them), then the text
    /// arguments for the whole emulator, for the platform and for the game, so a later one can override an earlier one.
    /// </summary>
    public static string BuildArguments(AppSettings settings, EmulatorDefinition emulator, EmulatorHost host, string platformSlug, int romId)
    {
        var parts = new List<string>();
        foreach (var r in Resolve(settings, emulator, host, platformSlug, romId))
            if (r.Effective is { Arguments.Length: > 0 } c) parts.Add(c.Arguments);
        parts.Add(settings.ExtraArgsFor(emulator.Id));                                   // the settings file's emulator-wide text
        parts.Add(settings.ExtraArgsForPlatform(platformSlug, emulator.Id));
        if (romId > 0) parts.Add(settings.ExtraArgsForGame(romId, emulator.Id));
        return string.Join(' ', parts.Where(p => p.Length > 0));
    }
}
