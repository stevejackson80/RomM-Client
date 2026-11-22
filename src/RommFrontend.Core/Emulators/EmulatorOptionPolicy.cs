using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Emulators;

/// <summary>Works out the value of each emulator option for a game: its own choice, else the platform's, else nothing.</summary>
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
