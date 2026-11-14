using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// "Game updates" in a game's Options: looks up the updates Sony has for a PlayStation 3 game, and downloads and installs them in
/// RPCS3 when asked. Nothing is looked up or downloaded until the player picks it.
/// </summary>
internal sealed class GameUpdatesMenu(AppServices services, MainWindow ui)
{
    /// <summary>Whether the emulator that plays the game can be given updates by this app (RPCS3 so far).</summary>
    public static bool Applies(EmulatorDefinition? emulator) => emulator?.Id == "rpcs3";

    public async Task ShowAsync(RommRom rom)
    {
        var platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
        if (platform is null || services.Emulators.GetRequirement(platform.Slug, rom.Id) is not { } req || !Applies(req.Emulator)) return;

        if (!req.Installed)
        {
            await ui.ChoiceAsync("RPCS3 isn't installed yet",
                "Updates are installed into RPCS3. Download it from the Platforms page, or press play on a PlayStation 3 game, and then come back.", "OK");
            return;
        }
        if (!services.Cache.IsRomCached(rom))
        {
            await ui.ChoiceAsync("Download the game first",
                $"{rom.Title} has to be on this computer so that its updates can be matched to it. Use Download game in its Options, then come back.", "OK");
            return;
        }

        Ps3UpdateStatus status;
        string romPath;
        try
        {
            using var progress = ui.BeginProgress("Looking for updates");
            var bios = await services.Cache.EnsureFirmwareAsync(platform, progress, progress.Token);
            if (req.Emulator.CheckFirmware?.Invoke(bios, services.Emulators.InstallDir(req.Emulator)) is { } problem)
            {
                progress.Dispose();
                await ui.ChoiceAsync("RPCS3 needs more files", problem, "OK");
                return;
            }
            romPath = await services.Cache.EnsureRomAsync(rom, progress, progress.Token);   // already downloaded: nothing is fetched
            await services.Emulators.PrepareRomAsync(req, romPath, bios, progress, progress.Token, rom.Id);   // the firmware, and unpacking a ZIP
            progress.Report(("Asking Sony's update server", double.NaN));
            status = await services.Emulators.CheckPs3UpdatesAsync(req, romPath, progress.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            await ui.ChoiceAsync("Couldn't look for updates", ex.Message, "OK");
            return;
        }

        if (status.Latest is null)
        {
            await ui.ChoiceAsync("No updates", $"Sony has no updates for {rom.Title} ({status.TitleId}).", "OK");
            return;
        }
        if (!status.UpdateAvailable)
        {
            await ui.ChoiceAsync("Up to date", $"{rom.Title} is at version {status.InstalledVersion}, the newest one Sony has.", "OK");
            return;
        }

        var pending = status.Pending;
        var have = status.InstalledVersion is { } v ? $"version {v}" : "no version";
        var what = pending.Count == 1
            ? $"1 update ({Format.Bytes(status.PendingBytes)})"
            : $"{pending.Count} updates ({Format.Bytes(status.PendingBytes)} in all), one after the other";
        var go = await ui.ChoiceAsync("Update available",
            $"{rom.Title} has {have} installed; Sony has version {status.Latest.Version}.\n\n" +
            $"{what} will be downloaded from Sony's update servers and installed in RPCS3.",
            "Install", "Cancel");
        if (go != 0) return;

        try
        {
            using var progress = ui.BeginProgress($"Updating {rom.Title}");
            await services.Emulators.InstallPs3UpdatesAsync(req, romPath, status, progress, progress.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            await ui.ChoiceAsync("The update didn't install", ex.Message, "OK");
            return;
        }
        await ui.ChoiceAsync("Updated", $"{rom.Title} is now at version {status.Latest.Version}. It is used the next time the game starts.", "OK");
    }
}
