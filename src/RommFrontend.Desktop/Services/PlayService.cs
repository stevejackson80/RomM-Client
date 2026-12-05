using RommFrontend.Core;
using RommFrontend.Desktop.Views;
using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Stats;
using System.Diagnostics;
using RommFrontend.Core.Storage;

namespace RommFrontend.Desktop.Services;

/// <summary>Orchestrates: emulator install (with consent) → BIOS → ROM → configure → launch.</summary>
internal sealed class PlayService(AppServices services, MainWindow ui)
{
    private System.Diagnostics.Process? _running;
    private EmulatorRequirement? _runningReq;
    private volatile bool _stopRequested;
    private string _runningRomPath = "";
    private int _runningRomId;

    /// <summary>How long the Discord status stays after the emulator has closed and the progress has been saved.</summary>
    internal static readonly TimeSpan DiscordGrace = TimeSpan.FromSeconds(8);

    private static string When(DateTimeOffset t) => t.ToLocalTime().ToString("d MMM yyyy HH:mm");

    /// <summary>One line per kind of progress: a game's save and its extra data are one save to the player, so they are listed once, by the newest date.</summary>
    internal static List<string> Lines(IEnumerable<SaveStatus> need) => need
        .GroupBy(s => s.Item.Kind == SaveKind.State)
        .Select(g =>
        {
            DateTimeOffset server = g.Max(s => s.Server!.UpdatedAt);
            DateTimeOffset local = g.Where(s => s.Local is not null).Select(s => s.Local!.UpdatedAt).DefaultIfEmpty().Max();
            string name = g.Key ? "Saved position (resume point)" : "In-game save";
            return $"•  {name}: server {When(server)}" + (g.Any(s => s.Local is not null) ? $", this computer {When(local)}" : ", none on this computer");
        }).ToList();

    /// <summary>
    /// Looks at the server's saves for the game before it starts. If the server has progress that differs from this
    /// computer's, the player chooses: continue with the server's, keep this computer's, or start fresh. Returns false
    /// when the player cancels. Never blocks play for long: a slow or unreachable server just means playing as-is.
    /// </summary>
    private async Task<bool> PrepareSavesAsync(RommRom rom, IReadOnlyList<SaveItem> items, EmulatorRequirement req, string romPath)
    {
        RommApiClient? client = services.Client;
        if (client is null) return true;

        SaveCheck check;
        using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(10)))
        {
            try
            {
                await services.EnsureDeviceAsync(client);
                check = await services.Saves.InspectAsync(rom.Id, items, cts.Token);
            }
            catch (Exception ex) when (ex is OperationCanceledException or RommApiException) { return true; }
        }
        if (!check.Online) return true;

        IReadOnlyList<SaveStatus> need = check.NeedingChoice;
        if (need.Count == 0) return true;

        List<string> lines = Lines(need);
        // Short button names (they have to fit a row of four); the message says what each one does.
        const string ServerChoice = "Server", LocalChoice = "Local", NewChoice = "New", CancelChoice = "Cancel";
        bool hasLocal = need.Any(s => s.Local is not null);
        List<string> options = new() { ServerChoice };
        if (hasLocal) options.Add(LocalChoice);
        options.Add(NewChoice);
        options.Add(CancelChoice);

        int pick = await ui.ChoiceAsync($"Saved progress \u2013 {rom.Title}",
            "Your RomM server has saved progress for this game that differs from this computer's.\n\n" + string.Join("\n", lines) +
            "\n\nServer \u2013 continue with the server's save" +
            (hasLocal ? "\nLocal \u2013 keep this computer's save" : "") +
            "\nNew \u2013 start a new game; it replaces the server's save once it saves (a backup is kept here)",
            0, options.ToArray());
        if (pick < 0 || options[pick] == CancelChoice) return false;

        string choice = options[pick];
        try
        {
            if (choice == ServerChoice)
            {
                using (ProgressDialog progress = ui.BeginProgress("Downloading your save"))
                {
                    foreach (SaveStatus s in need) await services.Saves.DownloadAsync(rom.Id, s, progress.Token);
                    // A leftover resume point from this computer would be loaded over the save just downloaded: set it aside.
                    foreach (SaveStatus? s in check.Items.Where(i => !need.Contains(i) && i.Item.Kind == SaveKind.State && i.Local is not null))
                        services.Saves.DiscardLocal(rom.Id, s);
                }
            }
            else if (choice == LocalChoice)
            {
                foreach (SaveStatus? s in need.Where(n => n.Local is not null)) services.Saves.KeepLocal(rom.Id, s);
            }
            else
            {
                services.Emulators.ClearEmulatorSaves(req, romPath, rom.Id); // the emulator's own folders too, or it would still find the old save
                foreach (SaveStatus? s in check.Items.Where(i => i.Local is not null || i.Server is not null)) services.Saves.StartFresh(rom.Id, s);
            }
        }
        catch (Exception ex) when (ex is RommApiException or IOException or InvalidOperationException)
        {
            int again = await ui.ChoiceAsync("Couldn't get your save", ex.Message + "\n\nPlay with what is on this computer instead?", 1, ["Play anyway", "Cancel"]);
            return again == 0;
        }
        return true;
    }

    /// <summary>After the game closes: sends changed saves to the server, or remembers them for the next sync when it can't.</summary>
    private async Task PushSavesAsync(RommRom rom, IReadOnlyList<SaveItem> items, PlayingDialog? playing = null)
    {
        if (services.Client is null) return;
        try
        {
            using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(30)))
            {
                playing?.SetDetail("Sending your progress to the server\u2026");
                using (ProgressDialog? progress = playing is null ? ui.BeginProgress("Saving your progress to the server") : null)
                {
                    await services.EnsureDeviceAsync(services.Client);
                    await services.Saves.PushChangesAsync(rom.Id, items, cts.Token);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or RommApiException or IOException)
        {
            // kept on this computer and retried at the next sync
        }
    }

    /// <summary>
    /// What plays a game, in words ("RetroArch \u00b7 Genesis Plus GX", "Dolphin", "RPCS3"). The platform is not part of it (it is
    /// said next to it), and only RetroArch has a core to name: the other emulators play their own platform.
    /// </summary>
    internal static string EmulatorLabel(EmulatorRequirement req) =>
        req.Core is { } core ? $"{req.Emulator.ShortName} \u00b7 {PlatformCatalog.CoreLabel(core)}" : req.Emulator.ShortName;

    /// <summary>What the "Playing" screen shows: the platform, what plays the game, whether it resumes, and how long it has been played.</summary>
    private PlayingInfo PlayingInfoFor(RommRom rom, RommPlatform platform, EmulatorRequirement req, IReadOnlyList<SaveItem> saveItems)
    {
        string emulator = EmulatorLabel(req);
        List<string> chips = new() { platform.Title, emulator };
        ResumeStatus resume = ResumePolicy.Resolve(services.Settings, req.Emulator, services.Emulators.Host, platform.Slug, rom.Id);
        if (resume.Available)
            chips.Add(!resume.Enabled ? "Resume point off"
                : saveItems.Any(i => i.Kind == SaveKind.State && i.Exists) ? "Resuming where you left off" : "Resume point on");
        if (services.Client is not null && saveItems.Count > 0) chips.Add("Saves sync to your server");

        PlayTimeStat? played = services.Library.Current is { } lib && lib.Playtime.TryGetValue(rom.Id, out PlayTimeStat? s) ? s : null;
        DateTimeOffset? last = played?.LastEnd is { } end ? new DateTimeOffset(DateTime.SpecifyKind(end, DateTimeKind.Utc))
            : services.History.Recent(int.MaxValue).FirstOrDefault(h => h.RomId == rom.Id)?.LastPlayed;
        return new PlayingInfo(rom.Title, emulator, chips, StatsFormat.Duration(played?.TotalMs ?? 0), StatsFormat.Ago(last, DateTimeOffset.Now));
    }

    /// <summary>Fetches the game's cover (it may need downloading) and puts it on the "Playing" screen; the letter tile shows until then.</summary>
    private async Task ShowCoverAsync(RommRom rom, PlayingDialog playing)
    {
        try
        {
            using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(8)))
            {
                if (await services.Cache.GetCoverAsync(rom, cts.Token) is { } file && Ui.Images.Load(file, 400) is { } bitmap) playing.SetCover(bitmap);
            }
        }
        catch (Exception) { /* no cover: the letter tile stays */ }
    }

    /// <summary>Closes the game that is running, if any: politely first, then by force if it ignores that.</summary>
    public void StopRunningGame()
    {
        Process? proc = _running;
        if (proc is null) return;
        _stopRequested = true;   // the player asked for this, so the exit is not a failure
        EmulatorRequirement? req = _runningReq;
        string romPath = _runningRomPath;
        int romId = _runningRomId;
        _ = Task.Run(async () =>
        {
            try
            {
                if (proc.HasExited) return;
                if (req is not null)
                {
                    // e.g. save a state first, for emulators that can't do it when they close
                    using (CancellationTokenSource cap = new(TimeSpan.FromSeconds(10)))
                    {
                        try { await services.Emulators.BeforeStopAsync(req, romPath, romId, proc, cap.Token); }
                        catch (OperationCanceledException) { }
                    }
                }
                if (proc.HasExited) return;
                ProcessControl.RequestClose(proc);
                using (CancellationTokenSource grace = new(TimeSpan.FromSeconds(4)))
                {
                    try { await proc.WaitForExitAsync(grace.Token); }
                    catch (OperationCanceledException) { if (!proc.HasExited) proc.Kill(entireProcessTree: true); }
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
        });
    }

    /// <summary>Says that the chosen core can't open this game file, and what to do instead.</summary>
    private Task TellCannotOpenAsync(EmulatorRequirement req, string fileName)
    {
        string fix = PlatformCatalog.CoreThatCanOpen(req.PlatformSlug, fileName) is { } other
            ? $"Choose {PlatformCatalog.CoreLabel(other)} under Emulator in the game's options."
            : "Choose another emulator under Emulator in the game's options.";
        return ui.ChoiceAsync("Can't open this game", $"{PlatformCatalog.CoreLabel(req.Core!)} can't open {fileName}. {fix}", "OK");
    }

    /// <summary>
    /// The first game on a platform whose controls are left to the emulator: says so once, and where to go if they are not right.
    /// Nothing is said for an emulator the app does not set controls up for anyway, or once the player chose Custom.
    /// </summary>
    internal async Task TellAboutControlsAsync(RommPlatform platform, EmulatorRequirement req)
    {
        AppSettings settings = services.Settings;
        if (!Core.Controllers.ControllerSupport.Uses(req.Emulator.Id)) return;
        if (settings.ControllerModeFor(platform.Slug) != Core.Controllers.ControllerMode.EmulatorOwn || settings.ControllerHintSeen(platform.Slug)) return;
        settings.MarkControllerHintSeen(platform.Slug);
        services.SaveSettings();
        await ui.ChoiceAsync("Controls", Core.Controllers.ControllerModes.FirstLaunchText(req.Emulator.Name, platform.Title), "OK");
    }

    /// <summary>Looks for new or different files on the server for a game downloaded earlier. Never stops a game from starting: null when it can't be done.</summary>
    private async Task<ContentChanges?> CheckForChangesAsync(EmulatorRequirement req, RommRom rom, string romPath, ProgressDialog progress)
    {
        progress.Report(($"Checking {rom.Title}", double.NaN));
        try { return await services.Emulators.CheckContentAsync(req, rom, romPath, services.Cache, progress.Token); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
    }

    /// <summary>
    /// Does what "Download" promises for the changes: the game is downloaded again if its own files are different (saved progress is kept),
    /// and the PlayStation 3 updates the server holds are installed. New extra content is fetched after this, as it always is. Returns the
    /// game's path (new if it was downloaded again).
    /// </summary>
    private async Task<string> ApplyChangesAsync(EmulatorRequirement req, RommRom rom, string romPath, IReadOnlyList<string> bios, ContentChanges changes)
    {
        List<string> problems = new();
        using (ProgressDialog progress = ui.BeginProgress(rom.Title))
        {
            if (changes.GameChanged)
            {
                bool replaced = false;
                try
                {
                    romPath = await services.Cache.ReplaceRomAsync(rom, progress, progress.Token);
                    replaced = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The copy that was here is put back, so the game still starts.
                    problems.Add($"The new game files didn't download, so the game on this computer is used as it is. {ReasonFor(ex, "Something went wrong while downloading.")}");
                }
                if (replaced) await services.Emulators.PrepareRomAsync(req, romPath, bios, progress, progress.Token, rom.Id);
            }
            if (changes.Ps3 is { UpdateAvailable: true } status)
            {
                try { await services.Emulators.InstallPs3UpdatesAsync(req, rom, romPath, status, services.Client, uploadToServer: false, progress, progress.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException) { problems.Add("The update didn't install. " + ReasonFor(ex, "Something went wrong while installing.")); }
            }
        }
        if (problems.Count > 0) await ui.ShowProblemAsync("Some new files weren't fetched", string.Join("\n\n", problems), ProblemInfo.For(services, rom));
        return romPath;
    }

    /// <summary>The answer the dialog's button index stands for. Dismissing it (Back, -1) is a Cancel, so a stray key never starts a download.</summary>
    internal static ChangesChoice ChoiceFor(int pick) => pick switch { 0 => ChangesChoice.Download, 1 => ChangesChoice.Ignore, _ => ChangesChoice.Cancel };

    /// <summary>Plain words for why a step failed: our own messages are written for the player, anything else gets a fixed sentence naming the step.</summary>
    internal static string ReasonFor(Exception ex, string whatFailed) =>
        ex is RommApiException or InvalidDataException or InvalidOperationException or IOException && ex.Message.Length > 0
            ? ex.Message
            : $"{whatFailed} Check the connection to your RomM server and try again.";

    /// <summary>The question put to the player when a game has new or different files on the server.</summary>
    internal static string ChangesText(RommRom rom, ContentChanges changes)
    {
        System.Text.StringBuilder text = new($"The RomM server has files for {rom.Title} that are new or different from the ones on this computer:\n");
        foreach ((ContentGroup group, string heading) in new[] { (ContentGroup.Game, "Game files"), (ContentGroup.Update, "Updates"), (ContentGroup.Extra, "Extra content") })
        {
            List<ContentChange> items = changes.Items.Where(i => i.Group == group).ToList();
            if (items.Count == 0) continue;
            text.Append($"\n{heading}:\n");
            foreach (ContentChange item in items.Take(6)) text.Append($"•  {item.Name} ({(item.IsNew ? "new" : "changed")}, {Ui.Format.Bytes(item.Bytes)})\n");
            if (items.Count > 6) text.Append($"•  and {items.Count - 6} more\n");
        }
        text.Append($"\nDownload them now ({Ui.Format.Bytes(changes.Bytes)})?");
        if (changes.GameChanged) text.Append(" The game itself is different, so it downloads again. Saved progress is kept.");
        text.Append(" Ignore starts the game as it is, and you are asked again only when the server changes.");
        return text.ToString();
    }

    public async Task PlayAsync(RommRom rom)
    {
        RommPlatform? platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
        if (platform is null)
        {
            await ui.ChoiceAsync("Unknown platform", "This game's platform is missing from the local library. Try syncing.", "OK");
            return;
        }

        EmulatorRequirement? req = services.Emulators.GetRequirement(platform.Slug, rom.Id);   // the game's own choice, else its platform's
        if (req is null)
        {
            EmulatorHost host = services.Emulators.Host;
            await ui.ChoiceAsync("No emulator available",
                host.IsLinux
                    ? $"There is no built-in emulator for {platform.Title} on Linux yet. Games for the retro consoles RetroArch covers (NES, SNES, Mega Drive, Game Boy and more) can be played."
                    : $"There is no built-in emulator for {platform.Title} ({platform.Slug}).", "OK");
            return;
        }
        if (PlatformCatalog.CannotOpen(req.Core, rom.FsName))   // known from the server's name, before anything is downloaded
        {
            await TellCannotOpenAsync(req, rom.FsName);
            return;
        }

        try
        {
            if (!req.Installed)
            {
                string what = req.Core is null ? req.Emulator.Name : $"{req.Emulator.Name} with the {req.Core} core";
                int choice = await ui.ChoiceAsync("Emulator required",
                    $"{platform.Title} games need {what} ({services.Emulators.DownloadSize(req)}).\n\n" +
                    "It will be downloaded from its official source and configured automatically.",
                    "Install", "Cancel");
                if (choice != 0) return;

                using (ProgressDialog install = ui.BeginProgress($"Installing {req.Emulator.Name}"))
                {
                    await services.Emulators.InstallAsync(req, install, install.Token);
                }
            }

            await TellAboutControlsAsync(platform, req);

            string romPath;
            IReadOnlyList<string> bios;
            string? dlcProblems = null;   // extra content that was not installed because it was not right, to tell the player about
            bool wasCached = services.Cache.IsRomCached(rom);
            ContentChanges? changes = null;
            using (ProgressDialog prep = ui.BeginProgress(rom.Title))
            {
                bios = await services.Cache.EnsureFirmwareAsync(platform, prep, prep.Token);
                if ((req.Emulator.CheckFirmware?.Invoke(bios, services.Emulators.InstallDir(req.Emulator))
                     ?? (req.Emulator.IsRetroArch ? RetroArchFirmware.Problem(req.PlatformSlug, req.Core ?? PlatformCatalog.DefaultCore(req.PlatformSlug), platform.Title, bios) : null)) is { } problem)
                {
                    prep.Dispose();
                    await ui.ChoiceAsync($"{req.Emulator.Name} needs more files", problem, "OK"); // before downloading a big game
                    return;
                }
                romPath = await services.Cache.EnsureRomAsync(rom, prep, prep.Token);
                // e.g. a 3DS game Azahar would refuse as "encrypted" is made acceptable here, with progress shown
                await services.Emulators.PrepareRomAsync(req, romPath, bios, prep, prep.Token, rom.Id);
                // A game downloaded earlier may have new or different files on the server by now (more downloadable content, an update).
                if (wasCached) changes = await CheckForChangesAsync(req, rom, romPath, prep);
            }

            // What is new on the server is fetched only if the player says so, once per set of changes.
            bool fetchNew = true;
            if (changes is { IsEmpty: false })
            {
                if (services.Cache.IgnoredChanges(rom) == changes.Key) fetchNew = false;
                else
                {
                    ChangesChoice choice = ChoiceFor(await ui.ChoiceAsync("New files on the server", ChangesText(rom, changes), 0, ["Download", "Ignore", "Cancel"]));
                    if (choice == ChangesChoice.Cancel) return;
                    if (choice == ChangesChoice.Ignore) { services.Cache.IgnoreChanges(rom, changes.Key); fetchNew = false; }
                    else romPath = await ApplyChangesAsync(req, rom, romPath, bios, changes);
                }
            }

            // The file that is launched can differ from the server's name: a ZIP, a folder holding the game, or new files just fetched.
            if (EmulatorManager.FileTheCoreCannotOpen(req, romPath) is { } unreadable)
            {
                await TellCannotOpenAsync(req, unreadable);
                return;
            }

            using (ProgressDialog prep = ui.BeginProgress(rom.Title))
            {
                // Downloadable content kept with the game on the server, for emulators that can use it. A bonus: if it can't be
                // fetched now (offline), the game still starts and it is tried again next time.
                try { dlcProblems = (await services.Emulators.EnsureDlcAsync(req, rom, romPath, services.Cache, prep, prep.Token, fetchNew))?.ProblemText(); }
                catch (Exception ex) when (ex is not OperationCanceledException) { }
            }
            if (dlcProblems is not null) await ui.ChoiceAsync("Problem with extra content", dlcProblems, "OK");

            // Bring this game's saved progress up to date from the server (asks the player when it differs from this computer's).
            services.Emulators.CarryOverOldSaves(req, romPath, rom.Id);   // first, so this computer's progress is where the sync looks
            IReadOnlyList<SaveItem> saveItems = services.Emulators.SaveItemsFor(req, romPath, rom.Id, rom.FsNameNoExt);
            services.SaveGuard.Claim(saveItems);   // another account's saves in a shared emulator folder are set aside first
            if (saveItems.Count > 0 && !await PrepareSavesAsync(rom, saveItems, req, romPath)) return;

            services.History.Record(rom.Id); // feeds the "Continue playing" row
            // This window stays where it is, under a dialog that says what is happening, so there is an answer on screen the
            // moment the emulator is asked to start and again the moment it closes.
            PlayingDialog playing = ui.BeginPlaying(PlayingInfoFor(rom, platform, req, saveItems), StopRunningGame);
            _ = ShowCoverAsync(rom, playing);
            ui.SetGameRunning(true);
            DateTime started = DateTime.UtcNow;
            string? failure = null;
            _stopRequested = false;
            try
            {
                services.Activity.Add($"Starting a {platform.Title} game in {EmulatorLabel(req)}");
                using (Process proc = await services.Emulators.LaunchAsync(req, romPath, bios, CancellationToken.None, rom.Id, ui.CurrentGamepad))
                {
                    _running = proc;
                    _runningReq = req;
                    _runningRomPath = romPath;
                    _runningRomId = rom.Id;
                    playing.Set(PlayingStage.Playing);
                    services.Presence.Playing(new Core.Discord.PresenceInfo(rom.Title, platform.Title, EmulatorLabel(req), new DateTimeOffset(started, TimeSpan.Zero)));   // on Discord, if the player turned that on
                    _ = services.Emulators.AfterStartAsync(req, romPath, rom.Id, proc, CancellationToken.None);
                    _ = WindowFocus.BringToFrontAsync(proc); // this window is still up, so make sure the emulator opens in front of it
                    try { await proc.WaitForExitAsync(); }
                    finally { _running = null; }
                    services.EmulatorLogs.Remember(req.Emulator.Id, OutputTail.Of(proc));   // kept in memory for a problem report, if the player sends one
                    string output = OutputTail.Of(proc);
                    TimeSpan ran = DateTime.UtcNow - started;
                    failure = EmulatorExit.Describe(req.Emulator.Name, proc.ExitCode, ran, _stopRequested, output);
                    if (failure is not null)
                    {
                        // It stopped badly: look in the logs it wrote for the reason (a missing ROM file, a missing BIOS) and say it in words.
                        FailureFinding finding = EmulatorFailure.Investigate(services.Emulators.InstallDir(req.Emulator), started, output);
                        failure = EmulatorExit.Describe(req.Emulator.Name, proc.ExitCode, ran, _stopRequested, finding.Output, finding.Reason);
                    }
                }
            }
            finally
            {
                playing.Set(PlayingStage.Closing);
                try
                {
                    ui.SetGameRunning(false);
                    await services.NoteSessionAsync(rom.Id, started, DateTime.UtcNow); // playtime for the server's stats
                    services.Emulators.CaptureSaves(req, romPath, rom.Id, started);
                    if (saveItems.Count > 0)
                    {
                        await PushSavesAsync(rom, saveItems, playing);   // the "Playing" screen says so itself
                        await services.RefreshSaveCountsAsync();         // the Home page's save and state counts
                    }
                }
                finally
                {
                    playing.Dispose();
                    services.Presence.ClearAfter(DiscordGrace);   // after the saving, and a few seconds more for Discord's own detection to catch up
                }
            }
            services.Activity.Add($"{req.Emulator.Name} closed after {(DateTime.UtcNow - started).TotalSeconds:0} s" + (failure is null ? "" : " (unexpectedly)"));
            if (failure is not null) await ui.ShowProblemAsync($"{req.Emulator.Name} closed unexpectedly", failure, new ProblemInfo(platform.Title, EmulatorLabel(req)));
        }
        catch (OperationCanceledException) { /* user cancelled */ }
        catch (Exception ex)
        {
            ui.SetGameRunning(false);
            await ui.ShowProblemAsync("Could not start game", ex.Message, ProblemInfo.For(services, rom));
        }
    }
}
