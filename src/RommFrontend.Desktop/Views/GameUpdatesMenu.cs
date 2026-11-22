using RommFrontend.Desktop.Services;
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
        RommPlatform? platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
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
            using (ProgressDialog progress = ui.BeginProgress("Looking for updates"))
            {
                IReadOnlyList<string> bios = await services.Cache.EnsureFirmwareAsync(platform, progress, progress.Token);
                if (req.Emulator.CheckFirmware?.Invoke(bios, services.Emulators.InstallDir(req.Emulator)) is { } problem)
                {
                    progress.Dispose();
                    await ui.ChoiceAsync("RPCS3 needs more files", problem, "OK");
                    return;
                }
                romPath = await services.Cache.EnsureRomAsync(rom, progress, progress.Token);   // already downloaded: nothing is fetched
                await services.Emulators.PrepareRomAsync(req, romPath, bios, progress, progress.Token, rom.Id);   // the firmware, and unpacking a ZIP
                progress.Report(("Looking for updates", double.NaN));
                status = await services.Emulators.CheckPs3UpdatesAsync(req, rom, romPath, progress.Token);
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            await ui.ShowProblemAsync("Couldn't look for updates", ex.Message, ProblemInfo.For(services, rom));
            return;
        }

        if (status.Latest is null)
        {
            await ui.ChoiceAsync("No updates", $"Neither Sony nor your RomM server has updates for {rom.Title} ({status.TitleId}).", "OK");
            return;
        }
        if (!status.UpdateAvailable)
        {
            await ui.ChoiceAsync("Up to date", $"{rom.Title} is at version {status.InstalledVersion}, the newest one there is.", "OK");
            return;
        }

        IReadOnlyList<Ps3Patch> pending = status.Pending;
        int onServer = pending.Count(p => p.ServerFile is not null);
        int fromSony = pending.Count - onServer;
        string have = status.InstalledVersion is { } v ? $"version {v}" : "no version";
        string what = pending.Count == 1
            ? $"1 update ({Format.Bytes(status.PendingBytes)})"
            : $"{pending.Count} updates ({Format.Bytes(status.PendingBytes)} in all), one after the other";
        string where = (onServer, fromSony) switch
        {
            (0, _) => "downloaded from Sony's update servers",
            (_, 0) => "taken from your RomM server",
            _ => $"{onServer} taken from your RomM server and {fromSony} downloaded from Sony's update servers",
        };

        // Updates that come from Sony can also be kept on the RomM server. That adds files to the library (and RomM moves a game
        // that is a single file into a folder of its own to hold them), so it is asked each time.
        bool canSave = fromSony > 0 && services.Client is not null;
        string message = $"{rom.Title} has {have} installed; version {status.Latest.Version} is available.\n\n{what} will be {where} and installed in RPCS3.";
        if (canSave)
            message += "\n\nSave a copy on your RomM server as well: the files go in the game's update folder there, so they are kept with the game " +
                       "and installed from there next time. If the game is a single file on the server, RomM moves it into a folder of its own first.";
        string[] options = canSave ? new[] { "Install and save on server", "Install only", "Cancel" } : new[] { "Install", "Cancel" };
        int go = await ui.ChoiceAsync("Update available", message, 0, options);
        if (go < 0 || go == options.Length - 1) return;
        bool upload = canSave && go == 0;

        EmulatorManager.Ps3UpdateResult result;
        try
        {
            using (ProgressDialog progress = ui.BeginProgress($"Updating {rom.Title}"))
            {
                result = await services.Emulators.InstallPs3UpdatesAsync(req, rom, romPath, status, services.Client, upload, progress, progress.Token);
            }
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            await ui.ShowProblemAsync("The update didn't install", ex.Message, ProblemInfo.For(services, rom));
            return;
        }

        string done = $"{rom.Title} is now at version {status.Latest.Version}. It is used the next time the game starts.";
        if (result.Uploaded > 0)
            done += $"\n\n{(result.Uploaded == 1 ? "The update is" : $"{result.Uploaded} updates are")} now saved in the game's update folder on your RomM server. " +
                    "Sync the library to see them there.";
        if (result.UploadProblem is { } why)
            done += "\n\nNothing is wrong with the update: it is installed on this computer and the game is ready to play. " +
                    "Only the extra step of saving a copy on your RomM server didn't happen. " + why;
        await ui.ChoiceAsync("Updated", done, "OK");
    }
}
