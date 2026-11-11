using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;

namespace RommFrontend.App.Services;

/// <summary>Orchestrates: emulator install (with consent) → BIOS → ROM → configure → launch.</summary>
public sealed class PlayService(AppServices services, MainWindow ui)
{
    private System.Diagnostics.Process? _running;

    /// <summary>Closes the game that is running, if any: politely first, then by force if it ignores that.</summary>
    public void StopRunningGame()
    {
        var proc = _running;
        if (proc is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                if (proc.HasExited) return;
                proc.CloseMainWindow();
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                try { await proc.WaitForExitAsync(grace.Token); }
                catch (OperationCanceledException) { if (!proc.HasExited) proc.Kill(entireProcessTree: true); }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
        });
    }

    public async Task PlayAsync(RommRom rom)
    {
        var platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
        if (platform is null)
        {
            await ui.ChoiceAsync("Unknown platform", "This game's platform is missing from the local library. Try syncing.", "OK");
            return;
        }

        var req = services.Emulators.GetRequirement(platform.Slug);
        if (req is null)
        {
            await ui.ChoiceAsync("No emulator available",
                $"There is no built-in emulator for {platform.Title} ({platform.Slug}).", "OK");
            return;
        }

        try
        {
            if (!req.Installed)
            {
                var what = req.Core is null ? req.Emulator.Name : $"{req.Emulator.Name} with the {req.Core} core";
                var choice = await ui.ChoiceAsync("Emulator required",
                    $"{platform.Title} games need {what} ({req.Emulator.ApproxSize}).\n\n" +
                    "It will be downloaded from its official source and configured automatically.",
                    "Install", "Cancel");
                if (choice != 0) return;

                using var install = ui.BeginProgress($"Installing {req.Emulator.Name}");
                await services.Emulators.InstallAsync(req, install, install.Token);
            }

            string romPath;
            IReadOnlyList<string> bios;
            using (var prep = ui.BeginProgress(rom.Title))
            {
                bios = await services.Cache.EnsureFirmwareAsync(platform, prep, prep.Token);
                if (req.Emulator.CheckFirmware?.Invoke(bios) is { } problem)
                {
                    prep.Dispose();
                    await ui.ChoiceAsync($"{req.Emulator.Name} needs more files", problem, "OK"); // before downloading a big game
                    return;
                }
                romPath = await services.Cache.EnsureRomAsync(rom, prep, prep.Token);
            }

            services.History.Record(rom.Id); // feeds the "Continue playing" row
            ui.SetGameRunning(true);
            var started = DateTime.UtcNow;
            try
            {
                using var proc = await services.Emulators.LaunchAsync(req, romPath, bios, CancellationToken.None);
                _running = proc;
                _ = WindowFocus.BringToFrontAsync(proc); // the app has just minimised itself, so the emulator would open behind
                try { await proc.WaitForExitAsync(); }
                finally { _running = null; }
            }
            finally
            {
                ui.SetGameRunning(false);
                await services.NoteSessionAsync(rom.Id, started, DateTime.UtcNow); // playtime for the server's stats
            }
        }
        catch (OperationCanceledException) { /* user cancelled */ }
        catch (Exception ex)
        {
            ui.SetGameRunning(false);
            await ui.ChoiceAsync("Could not start game", ex.Message, "OK");
        }
    }
}
