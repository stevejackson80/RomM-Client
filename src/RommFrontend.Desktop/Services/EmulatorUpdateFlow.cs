using RommFrontend.Core;
using RommFrontend.Core.Emulators;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Services;

/// <summary>
/// Looking for newer emulators (and RetroArch cores) and updating them. Three ways in: at start-up in the background (the "Checking emulators"
/// sign shows beside the account; a screen opens only when something newer was found), from the main menu (everything installed), and from a
/// platform's options (what plays that platform, with one question and then the same download and install a first install shows).
/// </summary>
internal sealed class EmulatorUpdateFlow(AppServices services, MainWindow ui)
{
    private bool _busy;

    /// <summary>How long the start-up check waits before it looks again.</summary>
    internal static readonly TimeSpan CheckEvery = TimeSpan.FromDays(7);

    /// <summary>Whether the start-up check is due: it has never run, or ran a week or more ago.</summary>
    internal static bool Due(DateTimeOffset? lastChecked, DateTimeOffset now) => lastChecked is not { } at || now - at >= CheckEvery || at > now;

    /// <summary>At start-up, at most once a week: quietly. Nothing is said when nothing is newer or the internet cannot be reached.</summary>
    public async Task BackgroundAsync()
    {
        if (_busy || ui.GameRunning) return;
        if (!Due(services.Settings.EmulatorsCheckedAt, DateTimeOffset.UtcNow)) return;
        if (services.Emulators.InstalledTargets().Count == 0) return;
        if (ui.BeginEmulatorCheck() is not { } cts) return;
        _busy = true;
        UpdateCheckResult result;
        try { result = await services.Emulators.CheckAllAsync(cts.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { services.Activity.Add("Couldn't look for emulator updates: " + ex.Message); return; }
        finally { ui.EndEmulatorCheck(); _busy = false; }

        // Only a check that reached somewhere counts, so being offline at start-up does not use up the week.
        if (result.Checked > result.Failed)
        {
            services.Settings.EmulatorsCheckedAt = DateTimeOffset.UtcNow;
            services.SaveSettings();
        }

        services.Activity.Add(result.Updates.Count == 0
            ? $"Checked {result.Checked} emulator(s) for updates: none newer" + (result.Failed > 0 ? $" ({result.Failed} could not be reached)" : "")
            : $"Emulator updates available: {string.Join(", ", result.Updates.Select(u => u.Name))}");
        if (result.Updates.Count > 0 && !ui.HasDialogOpen && !ui.GameRunning) await OfferAsync(result.Updates);
    }

    /// <summary>From the main menu: everything installed, and a message either way.</summary>
    public async Task CheckAllAsync()
    {
        if (_busy) return;
        if (await GameRunningAsync()) return;
        IReadOnlyList<(EmulatorDefinition Emulator, string? Core)> targets = services.Emulators.InstalledTargets();
        if (targets.Count == 0)
        {
            await ui.ChoiceAsync("No emulators to update", "None is installed yet. An emulator is downloaded the first time a game for it is played.", "OK");
            return;
        }
        _busy = true;
        try
        {
            UpdateCheckResult? result;
            using (ProgressDialog progress = ui.BeginProgress("Checking for emulator updates"))
            {
                progress.Report(($"Looking at {targets.Count} installed", double.NaN));
                result = await RunCheckAsync(() => services.Emulators.CheckAsync(targets, progress.Token));
            }
            if (result is null) return;
            if (result.Updates.Count > 0) { await OfferAsync(result.Updates); return; }
            await ui.ChoiceAsync(result.Failed == result.Checked ? "Couldn't check for updates" : "Emulators are up to date", Nothing(result), "OK");
        }
        finally { _busy = false; }
    }

    /// <summary>From a platform's options: what plays this platform. A newer one is offered, and installed the way a first install is.</summary>
    /// <param name="onlyThis">Look at just <paramref name="which"/> (a RetroArch core by itself, say) and not at what it runs in.</param>
    public async Task CheckPlatformAsync(string slug, string title, EmulatorRequirement? which = null, bool onlyThis = false)
    {
        if (_busy) return;
        if ((which ?? services.Emulators.GetRequirement(slug)) is not { Installed: true } req)
        {
            await ui.ChoiceAsync("Nothing to update", "The emulator for this platform is not installed yet. It is downloaded the first time a game is played.", "OK");
            return;
        }
        if (await GameRunningAsync()) return;
        _busy = true;
        try
        {
            UpdateCheckResult? result;
            string what = onlyThis && req.Core is { } core ? PlatformCatalog.CoreLabel(core) : req.Emulator.Name;
            using (ProgressDialog progress = ui.BeginProgress($"Checking for an update to {what}"))
            {
                progress.Report(("Asking where it is published", double.NaN));
                result = await RunCheckAsync(() => onlyThis
                    ? services.Emulators.CheckAsync([(req.Emulator, req.Core)], progress.Token)
                    : services.Emulators.CheckAsync(req, progress.Token));
            }
            if (result is null) return;
            if (result.Updates.Count == 0)
            {
                await ui.ChoiceAsync(result.Failed == result.Checked ? "Couldn't check for updates" : "Up to date", Nothing(result, what), "OK");
                return;
            }

            string names = string.Join(" and ", result.Updates.Select(u => u.Name));
            string detail = string.Join("\n", result.Updates.Where(u => u.Detail.Length > 0).Select(u => $"{u.Name}: {u.Detail}"));
            int go = await ui.ChoiceAsync("Update available",
                $"A newer {names} is available for {title}." + (detail.Length > 0 ? "\n" + detail : "") +
                "\n\nIt is downloaded from its official source and installed over the one you have. Your settings and saves are kept.",
                0, ["Download and install", "Not now"]);
            if (go != 0) return;
            await InstallAsync(result.Updates, title);
        }
        finally { _busy = false; }
    }

    /// <summary>The same download and install as the first time: one progress screen, a line for each part.</summary>
    private async Task InstallAsync(IReadOnlyList<EmulatorUpdate> updates, string title)
    {
        EmulatorDefinition emulator = updates[0].Emulator;
        using (ProgressDialog install = ui.BeginProgress($"Updating {emulator.Name}"))
        {
            try
            {
                foreach (EmulatorUpdate update in updates) await services.Emulators.UpdateAsync(update, install, install.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                install.Dispose();
                await ui.ShowProblemAsync("Couldn't update the emulator", ex.Message, new ProblemInfo(title, emulator.Name));
                return;
            }
            install.Dispose();
            await ui.ChoiceAsync("Emulator updated", $"{emulator.Name} is up to date.", "OK");
        }
    }

    /// <summary>Shows the list of what is newer; what is ticked is downloaded side by side, and each line says how it went.</summary>
    public async Task OfferAsync(IReadOnlyList<EmulatorUpdate> updates)
    {
        using (EmulatorUpdatesDialog dialog = ui.BeginEmulatorUpdates(updates))
        {
            if (!await dialog.ChoiceTask) return;
            dialog.BeginRunning();
            IReadOnlyList<UpdateOutcome> outcomes = await services.Emulators.UpdateAllAsync(dialog.Selected, dialog.Report, dialog.Token);
            foreach (UpdateOutcome o in outcomes)
                services.Activity.Add(o.Error is null ? $"Updated {o.Update.Name}" : $"Couldn't update {o.Update.Name}: {o.Error.Message}");
            dialog.Finish(outcomes, dialog.Token.IsCancellationRequested);
            await dialog.Closed;
        }
    }

    /// <summary>Runs a check; null (after saying why, unless the player stopped it) when it could not be made.</summary>
    private async Task<UpdateCheckResult?> RunCheckAsync(Func<Task<UpdateCheckResult>> check)
    {
        try { return await check(); }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex)
        {
            await ui.ShowProblemAsync("Couldn't check for emulator updates", ex.Message);
            return null;
        }
    }

    private static string Nothing(UpdateCheckResult result, string? what = null) =>
        result.Failed == result.Checked
            ? "The places the emulators are published could not be reached. Check your internet connection and try again."
            : (what is null ? "Every emulator you have is the newest build." : $"{what} is the newest build.") +
              (result.Failed > 0 ? $"\n\n{result.Failed} could not be checked; try again later." : "");

    /// <summary>An emulator that is running holds its files, so nothing is updated while a game is open.</summary>
    private async Task<bool> GameRunningAsync()
    {
        if (!ui.GameRunning) return false;
        await ui.ChoiceAsync("A game is running", "Close the game first: an emulator can't be updated while it is open.", "OK");
        return true;
    }
}
