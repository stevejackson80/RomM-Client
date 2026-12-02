using RommFrontend.Core;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Services;

/// <summary>
/// The update check: asks the app's releases whether a newer version exists, and when one does, shows what it
/// brings and lets the player install it now, be reminded later (at a start-up at least 6 hours on), or ignore that version.
/// It runs at start-up in the background and from the menu ("Check for updates"), which always shows the newest version.
/// </summary>
internal sealed class UpdateFlow(AppServices services, MainWindow ui, Func<CancellationToken, Task<UpdateInfo?>>? check = null, Func<UpdateInfo, Task>? install = null, HttpClient? download = null,
    Func<string, UpdateInstaller.Outcome>? apply = null)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private bool _busy;

    internal static bool IsLinux => OperatingSystem.IsLinux();

    /// <summary>
    /// What checks for an update when none was given: null (the app) means GitHub is asked. The tests set it, so that no window a test opens ever
    /// asks the real releases list (a release newer than the test build then covered screens with its question part-way through tests).
    /// </summary>
    internal static Func<CancellationToken, Task<UpdateInfo?>>? DefaultCheck { get; set; }

    /// <summary>What to tell the player when GitHub is limiting requests from their network, and when it will answer again if it said.</summary>
    internal static string RateLimitMessage(DateTimeOffset? resetsAt) =>
        "GitHub is limiting how often update checks can be made from your network right now. Your internet connection is fine; " +
        (resetsAt is { } at ? $"try again after {at.ToLocalTime():HH:mm}." : "try again in a little while.");

    /// <param name="askedByUser">True from the menu: say so when there is nothing new or the check fails, and show even an ignored version.</param>
    public async Task CheckAsync(bool askedByUser)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            UpdateInfo? update;
            try
            {
                using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(20)))
                {
                    Func<CancellationToken, Task<UpdateInfo?>>? fetch = check ?? DefaultCheck;
                    update = fetch is null ? await UpdateService.CheckAsync(Http, UpdateService.CurrentVersion, IsLinux, cts.Token) : await fetch(cts.Token);
                }
            }
            catch (UpdateRateLimitedException limited)
            {
                // Not a problem with the connection: GitHub has used up what programs on this network may ask of it for now.
                if (askedByUser) await ui.ChoiceAsync("Couldn't check for updates", RateLimitMessage(limited.ResetsAt), "OK");
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException)
            {
                if (askedByUser) await ui.ChoiceAsync("Couldn't check for updates", "The releases page could not be reached. Check your internet connection and try again.", "OK");
                return;
            }

            if (update is null)
            {
                if (askedByUser) await ui.ChoiceAsync("You're up to date", $"RomM Client {UpdateService.CurrentVersion} is the newest version.", "OK");
                return;
            }
            if (!UpdatePolicy.ShouldOffer(services.Settings, update, DateTimeOffset.Now, askedByUser)) return;

            await OfferAsync(update);
        }
        finally { _busy = false; }
    }

    private async Task OfferAsync(UpdateInfo update)
    {
        string header = $"Version {update.Version} is available (you have {UpdateService.CurrentVersion})." +
                     (update.Published == default ? "" : $"\nReleased {update.Published.LocalDateTime:d MMM yyyy}" + (update.Prerelease ? " (pre-release)" : "") + ".") +
                     (update.Size > 0 ? $"\nDownload: {update.Size / 1024.0 / 1024.0:0.#} MB." : "");

        const int Install = 0, Later = 1, Ignore = 2;
        int pick = await ui.ShowNotesChoiceAsync("Update available", header, UpdateNotes.Blocks(update.Notes), ["Download and install", "Remind me later", "Ignore this version"]);
        switch (pick)
        {
            case Install: await (install is null ? InstallAsync(update) : install(update)); break;
            case Ignore:
                UpdatePolicy.Ignore(services.Settings, update);
                services.SaveSettings();
                break;
            case Later:
            default:   // closing the question counts as "later"
                UpdatePolicy.RemindLater(services.Settings, DateTimeOffset.Now);
                services.SaveSettings();
                break;
        }
    }

    private async Task InstallAsync(UpdateInfo update)
    {
        string file;
        string folder = Path.Combine(services.Paths.Downloads, "update-" + update.Version);
        CancellationToken cancel = default;
        try
        {
            using (ProgressDialog progress = ui.BeginProgress($"Downloading version {update.Version}"))
            {
                cancel = progress.Token;
                Progress<(long done, long? total)> report = new(x =>
                    progress.Report(("Downloading " + update.AssetName, x.total is > 0 ? (double)x.done / x.total.Value : double.NaN)));
                file = await UpdateInstaller.DownloadAsync(download ?? Http, update, folder, report, cancel);
            }
        }
        // The player's cancel can also surface as the connection or the file being torn down.
        catch (Exception) when (cancel.IsCancellationRequested) { return; }
        catch (InvalidDataException ex)
        {
            await ui.ShowProblemAsync("Update failed", ex.Message);   // our own words, about the checksum
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // The screen says what to do; the cause goes in the activity log, which an error report attaches.
            services.Activity.Add($"Update download: {ex.GetType().Name}: {ex.Message}");

            // A cancel the player did not ask for is a time-out. A refusal is also what a release being built again looks like for a
            // while: its checksums are gone until it finishes. A dropped connection can arrive as a plain IOException, so that
            // message cannot only blame the disk.
            await ui.ShowProblemAsync("Update failed", ex is HttpRequestException or HttpIOException or OperationCanceledException
                ? "The update couldn't be downloaded. Check your internet connection, or try again later."
                : "The update couldn't be downloaded. Check your internet connection, and that this folder has free space and can be written to:\n" + folder);
            return;
        }

        try
        {
            UpdateInstaller.Outcome outcome = apply is not null ? apply(file) : UpdateInstaller.Apply(file, IsLinux, AppContext.BaseDirectory, Environment.GetEnvironmentVariable("APPIMAGE"));
            if (outcome == UpdateInstaller.Outcome.SavedForManualInstall)
            {
                await ui.ChoiceAsync("Update downloaded", $"This copy can't update itself. The new version was saved as:\n{file}", "OK");
                return;
            }
            ui.Close();   // the installer / the new AppImage takes over from here
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            services.Activity.Add($"Update install: {ex.GetType().Name}: {ex.Message}");
            await ui.ShowProblemAsync("Update failed", $"The update couldn't be installed. You can run it yourself from:\n{file}");
        }
    }
}
