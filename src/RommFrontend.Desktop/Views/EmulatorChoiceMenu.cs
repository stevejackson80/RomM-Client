using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// Choosing which emulator (and for RetroArch which core) plays a platform's games, or a single game. Only emulators that can
/// really play the platform on this computer are offered. Saves and resume points belong to the emulator that made them, so
/// before changing one that has progress the player is warned (and nothing is deleted: switching back brings it back).
/// </summary>
internal sealed class EmulatorChoiceMenu(AppServices services, MainWindow ui, Func<RommRom, Task<bool>>? hasProgress = null)
{
    // ------------------------------------------------------------------ wording (pure, tested)

    /// <summary>The value beside an "Emulator" row: the emulator, and where the choice came from.</summary>
    public static string Value(EmulatorChoiceInfo current, bool chosenForGame, bool chosenForPlatform, bool forGame) =>
        chosenForGame ? current.Label + " · this game"
        : chosenForPlatform ? current.Label + (forGame ? " · from the platform" : "")
        : current.Label;

    /// <summary>The list shown when choosing: "not chosen" first (following the platform, or the default), then every valid emulator.</summary>
    public static IReadOnlyList<MenuEntry> Entries(IReadOnlyList<EmulatorChoiceInfo> valid, EmulatorChoiceInfo followed, EmulatorChoice? current, bool forGame)
    {
        string notChosen = forGame ? $"Same as the platform ({followed.Label})" : $"Default ({followed.Label})";
        List<MenuEntry> entries = new() { new(current is null ? "check" : "play", notChosen) };
        foreach (EmulatorChoiceInfo c in valid)
            entries.Add(new(current == c.Choice ? "check" : "play", c.IsDefault && !forGame ? c.Label + " · default" : c.Label));
        return entries;
    }

    /// <summary>The warning shown before a game changes emulator when it has progress with the one it uses now.</summary>
    public static string GameWarning(string game, string from, string to) =>
        $"{game} has saved progress with {from}.\n\n" +
        $"Saves and resume points are kept separately for each emulator, so {to} will start without them. " +
        $"Nothing is deleted: if you switch back to {from}, your progress is there again.";

    /// <summary>The warning shown before a platform changes emulator when games on it have been played.</summary>
    public static string PlatformWarning(int games, string from, string to) =>
        $"{games} game{(games == 1 ? "" : "s")} here {(games == 1 ? "has" : "have")} been played with {from} and may have saved progress with it.\n\n" +
        $"Saves and resume points are kept separately for each emulator, so {(games == 1 ? "it" : "they")} will start without them in {to}. " +
        $"Nothing is deleted: switching back brings it back. Games with an emulator of their own are not affected.";

    // ------------------------------------------------------------------ what is detected

    /// <summary>
    /// Whether a game has progress that its current emulator made: saves or resume points on this computer (when the game is
    /// downloaded) or on the server.
    /// </summary>
    public async Task<bool> HasProgressAsync(RommRom rom)
    {
        string slug = rom.PlatformSlug ?? "";
        if (services.Emulators.GetRequirement(slug, rom.Id) is not { } req) return false;

        if (services.Cache.IsRomCached(rom))
        {
            try
            {
                string romPath = await services.Cache.EnsureRomAsync(rom, null, CancellationToken.None);   // already cached: no download
                if (services.Emulators.SaveItemsFor(req, romPath, rom.Id, rom.FsNameNoExt).Any(i => i.Exists)) return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException) { /* fall through to the server */ }
        }

        if (services.Client is null) return false;
        string identity = EmulatorManager.SaveIdentity(req);
        try
        {
            using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(6)))
            {
                List<RommSave> saves = await services.Client.GetSavesAsync(rom.Id, cts.Token);
                string? legacy = EmulatorManager.LegacySaveIdentity(req);
                bool Mine(string? e) => string.Equals(e, identity, StringComparison.OrdinalIgnoreCase) || (legacy is not null && string.Equals(e, legacy, StringComparison.OrdinalIgnoreCase));
                if (saves.Any(s => Mine(s.Emulator))) return true;
                List<RommState> states = await services.Client.GetStatesAsync(rom.Id, cts.Token);
                return states.Any(s => Mine(s.Emulator));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or RommApiException or HttpRequestException) { return false; }
    }

    /// <summary>How many games on the platform have been played and follow the platform's emulator (so a change here would affect them).</summary>
    public int PlayedGamesFollowing(string platformSlug)
    {
        List<RommRom>? roms = services.Library.Current?.Roms;
        if (roms is null) return 0;
        Dictionary<int, RommRom> byId = roms.Where(r => string.Equals(r.PlatformSlug, platformSlug, StringComparison.OrdinalIgnoreCase)).ToDictionary(r => r.Id);
        return services.History.Recent(int.MaxValue).Count(h => byId.ContainsKey(h.RomId) && services.Settings.EmulatorForGame(h.RomId) is null);
    }

    // ------------------------------------------------------------------ the screens

    /// <summary>Choose the emulator for one game. Returns true when it changed.</summary>
    public async Task<bool> ChooseForGameAsync(RommRom rom)
    {
        string slug = rom.PlatformSlug ?? "";
        EmulatorHost host = services.Emulators.Host;
        IReadOnlyList<EmulatorChoiceInfo> valid = EmulatorCatalog.ChoicesFor(slug, host);
        if (valid.Count == 0)
        {
            await ui.ChoiceAsync("No emulator available", "There is no emulator for this game's system on this computer.", "OK");
            return false;
        }
        string? platformChoice = services.Settings.EmulatorForPlatform(slug);
        EmulatorChoiceInfo followed = EmulatorCatalog.Resolve(slug, null, platformChoice, host)!;
        EmulatorChoiceInfo current = EmulatorCatalog.Resolve(slug, services.Settings.EmulatorForGame(rom.Id), platformChoice, host)!;
        EmulatorChoice? ownChoice = EmulatorCatalog.Match(valid, services.Settings.EmulatorForGame(rom.Id))?.Choice;   // the game's own choice, if it is a valid one

        int pick = await ui.ShowMenuAsync("Emulator", Entries(valid, followed, ownChoice, forGame: true),
            $"{rom.Title} · only emulators that can play this system are listed. Saves and resume points are kept separately for each emulator.");
        if (pick < 0) return false;

        string? newKey = pick == 0 ? null : valid[pick - 1].Choice.Key;
        EmulatorChoiceInfo effective = EmulatorCatalog.Resolve(slug, newKey, platformChoice, host)!;
        if (effective.Choice != current.Choice && await (hasProgress ?? HasProgressAsync)(rom))
        {
            int go = await ui.ChoiceAsync("Change emulator?", GameWarning(rom.Title, current.Label, effective.Label), 1, ["Switch", "Cancel"]);
            if (go != 0) return false;
        }
        services.Settings.SetEmulatorForGame(rom.Id, newKey);
        services.SaveSettings();
        return true;
    }

    /// <summary>Choose the emulator for every game on a platform. Returns true when it changed.</summary>
    public async Task<bool> ChooseForPlatformAsync(string platformSlug, string platformTitle)
    {
        EmulatorHost host = services.Emulators.Host;
        IReadOnlyList<EmulatorChoiceInfo> valid = EmulatorCatalog.ChoicesFor(platformSlug, host);
        if (valid.Count == 0)
        {
            await ui.ChoiceAsync("No emulator available", $"There is no emulator for {platformTitle} on this computer.", "OK");
            return false;
        }
        EmulatorChoiceInfo defaultInfo = valid.First(c => c.IsDefault);
        EmulatorChoice? ownChoice = EmulatorCatalog.Match(valid, services.Settings.EmulatorForPlatform(platformSlug))?.Choice;

        int pick = await ui.ShowMenuAsync("Emulator", Entries(valid, defaultInfo, ownChoice, forGame: false),
            $"{platformTitle} · only emulators that can play this system are listed. A game can still choose its own.");
        if (pick < 0) return false;

        return await SetForPlatformAsync(platformSlug, pick == 0 ? null : valid[pick - 1].Choice.Key);
    }

    /// <summary>Sets the emulator for a platform (null: follow the default), warning first if played games would lose sight of their progress. Returns true when it changed.</summary>
    public async Task<bool> SetForPlatformAsync(string platformSlug, string? newKey)
    {
        EmulatorHost host = services.Emulators.Host;
        if (EmulatorCatalog.ChoicesFor(platformSlug, host).Count == 0) return false;
        EmulatorChoiceInfo current = EmulatorCatalog.Resolve(platformSlug, null, services.Settings.EmulatorForPlatform(platformSlug), host)!;
        EmulatorChoiceInfo effective = EmulatorCatalog.Resolve(platformSlug, null, newKey, host)!;
        if (effective.Choice != current.Choice && PlayedGamesFollowing(platformSlug) is int played and > 0)
        {
            int go = await ui.ChoiceAsync("Change emulator?", PlatformWarning(played, current.Label, effective.Label), 1, ["Switch", "Cancel"]);
            if (go != 0) return false;
        }
        services.Settings.SetEmulatorForPlatform(platformSlug, newKey);
        services.SaveSettings();
        return true;
    }
}
