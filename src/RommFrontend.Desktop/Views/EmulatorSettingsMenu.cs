using RommFrontend.Core;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// The emulator settings the player can change without knowing its command line, for a whole platform and for a single game:
/// the switches and lists the emulator offers (<see cref="EmulatorOption"/>) and free-text arguments for anything else.
/// A game follows its platform unless it has a choice of its own, and every row says which of the two it is showing.
/// </summary>
internal sealed class EmulatorSettingsMenu(AppServices services, MainWindow host)
{
    // ------------------------------------------------------------------ wording (pure, tested)

    /// <summary>What the emulator does when nothing is chosen: "Default: 1x (native)", or just "Default" when that isn't known.</summary>
    public static string DefaultText(ResolvedOption r) => r.DefaultChoice is { } d ? $"Default: {d.Label}" : "Default";

    /// <summary>What a game inherits when the platform has no choice: the emulator's default, named when it is known.</summary>
    private static string DefaultName(ResolvedOption r) => r.DefaultChoice is { } d ? $"default: {d.Label}" : "default";

    /// <summary>The value beside an option's row. For a game it says where the value came from and where it differs from the platform or the default.</summary>
    public static string Value(ResolvedOption r, bool forGame)
    {
        if (!forGame) return r.PlatformChoice?.Label ?? DefaultText(r);
        return (r.GameChoice, r.PlatformChoice) switch
        {
            ({ } game, { } platform) when game.Value == platform.Value => $"{game.Label} \u00b7 this game (same as the platform)",
            ({ } game, { } platform) => $"{game.Label} \u00b7 this game (platform: {platform.Label})",
            ({ } game, null) when r.DefaultChoice?.Value == game.Value => $"{game.Label} \u00b7 this game (same as the default)",
            ({ } game, null) => $"{game.Label} \u00b7 this game ({DefaultName(r)})",
            (null, { } platform) => $"{platform.Label} \u00b7 from the platform",
            _ => DefaultText(r),
        };
    }

    /// <summary>The value beside the "Emulator options" row: how many are set, and for a game how many of those it chose itself.</summary>
    public static string Summary(IReadOnlyList<ResolvedOption> options, bool forGame)
    {
        int fromPlatform = options.Count(o => o.Source == OptionSource.Platform);
        int fromGame = options.Count(o => o.Source == OptionSource.Game);
        if (!forGame) return fromPlatform == 0 ? "All default" : $"{fromPlatform} set";
        if (fromGame == 0 && fromPlatform == 0) return "All default";
        List<string> parts = new();
        if (fromGame > 0) parts.Add($"{fromGame} for this game");
        if (fromPlatform > 0) parts.Add($"{fromPlatform} from the platform");
        return string.Join(", ", parts);
    }

    /// <summary>The choices offered for one option: the level's own way of saying "not chosen" first, then the values (the emulator's default marked), with the current one ticked.</summary>
    public static IReadOnlyList<MenuEntry> Choices(ResolvedOption r, EmulatorHost host, bool forGame)
    {
        OptionChoice? current = forGame ? r.GameChoice : r.PlatformChoice;
        string notChosen = forGame
            ? $"Same as the platform ({r.PlatformChoice?.Label ?? DefaultName(r)})"
            : r.DefaultChoice is { } d ? $"Default: {d.Label}" : "Default (the emulator's own setting)";
        List<MenuEntry> entries = new() { new(current is null ? "check" : "play", notChosen) };
        foreach (OptionChoice c in r.Option.ChoicesFor(host))
            entries.Add(new(current?.Value == c.Value ? "check" : "play", c.Value == r.Option.DefaultValue ? c.Label + " \u00b7 default" : c.Label));
        return entries;
    }

    /// <summary>The note under an option's choices: what it does, and what the emulator does by default.</summary>
    public static string Footer(ResolvedOption r) =>
        r.DefaultChoice is { } d ? $"{r.Option.Description} The emulator's default is {d.Label}." : r.Option.Description;

    /// <summary>The value beside the "Extra arguments" row.</summary>
    public static string TextValue(string platformText, string gameText, bool forGame)
    {
        if (!forGame) return platformText.Length == 0 ? "None" : platformText;
        if (gameText.Length > 0) return platformText.Length > 0 ? $"{gameText} · this game (platform: {platformText})" : $"{gameText} · this game";
        return platformText.Length > 0 ? $"{platformText} · from the platform" : "None";
    }

    public static string KeyboardTitle(string emulatorName, string? gameTitle, string platformName) =>
        gameTitle is null ? $"Extra arguments for {emulatorName} · every {platformName} game" : $"Extra arguments for {emulatorName} · {gameTitle}";

    // ------------------------------------------------------------------ the screens

    private IReadOnlyList<ResolvedOption> Resolve(EmulatorDefinition emulator, string platformSlug, int romId)
    {
        HashSet<string> offered = services.Emulators.OptionsFor(emulator).Select(o => o.Id).ToHashSet();
        return EmulatorOptionPolicy.Resolve(services.Settings, emulator, services.Emulators.Host, platformSlug, romId)
            .Where(r => offered.Contains(r.Option.Id)).ToList();
    }

    /// <summary>The value for the "Emulator options" row, or null when the emulator has no options to offer.</summary>
    public string? OptionsRowValue(EmulatorDefinition emulator, string platformSlug, int romId) =>
        emulator.Options.Count == 0 ? null : Summary(Resolve(emulator, platformSlug, romId), romId > 0);

    public string TextRowValue(EmulatorDefinition emulator, string platformSlug, int romId) =>
        TextValue(services.Settings.ExtraArgsForPlatform(platformSlug, emulator.Id),
                  romId > 0 ? services.Settings.ExtraArgsForGame(romId, emulator.Id) : "", romId > 0);

    /// <summary>The list of options with their values; choosing one opens its choices. Pass romId 0 for a platform's own settings.</summary>
    public async Task ShowOptionsAsync(EmulatorDefinition emulator, string platformSlug, int romId, string subject)
    {
        bool forGame = romId > 0;
        EmulatorHost hostSystem = services.Emulators.Host;
        while (true)
        {
            IReadOnlyList<ResolvedOption> resolved = Resolve(emulator, platformSlug, romId);
            List<MenuEntry> entries = resolved.Select(r => new MenuEntry(r.Source == OptionSource.Default ? "play" : "check", r.Option.Label, Value(r, forGame))).ToList();
            int pick = await host.ShowMenuAsync("Emulator options", entries,
                forGame
                    ? $"{subject} · {emulator.Name}. A game follows its platform's choices unless you pick its own here."
                    : $"{subject} · {emulator.Name}. These apply to every game here unless a game has its own choice.");
            if (pick < 0) return;

            ResolvedOption r = resolved[pick];
            IReadOnlyList<OptionChoice> choices = r.Option.ChoicesFor(hostSystem);
            int chosen = await host.ShowMenuAsync(r.Option.Label, Choices(r, hostSystem, forGame), Footer(r));
            if (chosen < 0) continue;
            string? value = chosen == 0 ? null : choices[chosen - 1].Value;
            if (forGame) services.Settings.SetOptionForGame(romId, emulator.Id, r.Option.Id, value);
            else services.Settings.SetOptionForPlatform(platformSlug, emulator.Id, r.Option.Id, value);
            services.SaveSettings();
        }
    }

    /// <summary>The on-screen keyboard for text arguments (for anything the lists above don't cover); closing it saves, empty removes them.</summary>
    public async Task EditTextAsync(EmulatorDefinition emulator, string platformSlug, int romId, string? gameTitle, string platformName)
    {
        bool forGame = romId > 0;
        KeyboardResult result = await host.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = KeyboardTitle(emulator.Name, forGame ? gameTitle ?? "this game" : null, platformName),
            Initial = forGame ? services.Settings.ExtraArgsForGame(romId, emulator.Id) : services.Settings.ExtraArgsForPlatform(platformSlug, emulator.Id),
        });
        if (forGame) services.Settings.SetExtraArgsForGame(romId, emulator.Id, result.Text);
        else services.Settings.SetExtraArgsForPlatform(platformSlug, emulator.Id, result.Text);
        services.SaveSettings();
    }
}
