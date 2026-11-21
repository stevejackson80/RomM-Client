using RommFrontend.Desktop.Services;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop;

/// <summary>The top bar's Library, Emulators, Settings and About pages: what the main menu used to hold, grouped by what it is for.</summary>
public partial class MainWindow
{
    internal const int LibraryTab = 4;
    internal const int EmulatorsTab = 5;
    internal const int SettingsTab = 6;
    internal const int AboutTab = 7;

    private string ServerHost => Uri.TryCreate(_svc.Settings.ServerUrl, UriKind.Absolute, out var u) ? u.Host : _svc.Settings.ServerUrl;

    private ActionsPage NewLibraryPage() => new("Library", "Your RomM server and what has been synced from it.", () =>
    {
        PageRow[] rows =
        [
            new("sync", "Sync library", () => _svc.Library.Current is { } snap ? $"Last: {snap.SyncedAt.LocalDateTime:d MMM HH:mm}" : "Not synced yet",
                () => SyncAsync(silentOnFailure: false)),
            new("user", "Accounts", () => _svc.ActiveAccount is { } who ? $"{who.Label} · {who.Host}" : ServerHost,
                () => new AccountsMenu(_svc, this).ShowAsync()),
            new("server", "Server settings", () => ServerHost, () => { Navigate(new SetupView(_svc, this)); return Task.CompletedTask; }),
            new("sync", "Rename saves on the server", () => "To the names RomM's player uses", RelabelSavesAsync),
        ];
        return [new(null, rows)];
    });

    private ActionsPage NewEmulatorsPage() => new("Emulators", "Keep them up to date, install or remove them, and check a controller.", () =>
    {
        PageRow[] tools =
        [
            new("download", "Check for emulator updates", () => "Newer emulators and cores", () => EmulatorUpdates.CheckAllAsync()),
            new("platforms", "Controller test", () => "Check a controller, report a problem", () => new ControllerTestFlow(_svc, this, Joysticks).RunAsync()),
        ];
        var host = _svc.Emulators.Host;
        var list = EmulatorCatalog.All.Where(e => e.IsAvailableOn(host)).Select(e =>
        {
            var emulator = e;
            return new PageRow("play", emulator.Name,
                () => _svc.Emulators.IsInstalled(emulator)
                    ? "Installed" + (_svc.Emulators.InstalledVersion(emulator) is { Length: > 0 } version ? " \u00b7 " + version : "") + (emulator.IsRetroArch ? $" · {_svc.Emulators.InstalledTargets().Count(t => t.Emulator == emulator && t.Core is not null)} cores" : "")
                    : "Not installed",
                () => { Navigate(ManagerPages.ForEmulator(_svc, this, emulator)); return Task.CompletedTask; });
        }).ToList();
        return [new(null, tools), new("Emulators", list)];
    });

    private ActionsPage NewSettingsPage() => new("Settings", "How the app behaves, and your own settings for this account.", () =>
    {
        PageRow[] app =
        [
            new("fullscreen", "Fullscreen", () => WindowState == Avalonia.Controls.WindowState.FullScreen ? "On" : "Off", () => { ToggleFullscreen(); return Task.CompletedTask; }),
            new("music", "Autoplay soundtracks", () => _svc.Settings.AutoplaySoundtrack ? "On" : "Off", () =>
            {
                _svc.Settings.AutoplaySoundtrack = !_svc.Settings.AutoplaySoundtrack;
                _svc.SaveSettings();
                return Task.CompletedTask;
            }),
        ];
        PageRow[] profile =
        [
            new("user", "Discord status", () => !_svc.Presence.IsAvailable ? "Not set up" : _svc.Settings.DiscordPresence ? "On" : "Off", ToggleDiscordAsync),
            new("platforms", "Button style", ButtonStyleValue, ChooseButtonStyleAsync),
        ];
        return [new(null, app), new(_svc.ActiveAccount is { } who ? "For " + who.Label : "For this account", profile)];
    });

    private ActionsPage NewAboutPage() => new("About", "Updates, feedback and leaving the app.", () =>
    {
        var rows = new List<PageRow>
        {
            new("download", "Check for updates", () => "Version " + Core.Updates.UpdateService.CurrentVersion, () => Updates.CheckAsync(askedByUser: true)),
        };
        // Only when the app knows where to send them: nothing is sent unless the player asks, and they review it first.
        if (_svc.Reports.IsAvailable)
        {
            rows.Add(new("status", "Send feedback", () => "Tell us what you think", () => new ReportingFlow(_svc, this).FeedbackAsync()));
            rows.Add(new("flag", "Report a problem", () => "You see what is sent first", () => new ReportingFlow(_svc, this).ProblemAsync()));
        }
        return [new(null, rows), new(null, [new("power", "Quit", null, ConfirmQuitAsync, Danger: true)])];
    });

    /// <summary>Re-files RetroArch's saves and states on the server under the core's plain name (stella2014), the way RomM's web player does.</summary>
    private async Task RelabelSavesAsync()
    {
        var go = await ChoiceAsync("Rename saves on the server?",
            "RetroArch saves and save states made by earlier versions are filed on your server as \"retroarch-stella2014\" (or just \"retroarch\"). " +
            "RomM's own player files them as \"stella2014\". This files yours the same way, so the browser and this app share them.\n\n" +
            "States are moved. Saves are copied under the new name, every version, and the old copies are removed only once that worked. Games being played from now on are filed the new way already.",
            0, ["Rename", "Cancel"]);
        if (go != 0) return;
        if (_svc.Client is null) { await ChoiceAsync("Not connected", "Connect to your server first.", "OK"); return; }

        Core.Saves.SaveSyncService.RelabelResult result;
        using (var progress = BeginProgress("Renaming saves on the server"))
        {
            try
            {
                result = await _svc.Saves.RelabelServerAsync(id => _svc.Library.Current?.Roms.FirstOrDefault(r => r.Id == id)?.PlatformSlug,
                    new Progress<string>(line => progress.Report((line, double.NaN))), progress.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is Core.Api.RommApiException or InvalidOperationException)
            {
                progress.Dispose();
                await ShowProblemAsync("Couldn't rename the saves", ex.Message, new ProblemInfo(null, "RetroArch"));
                return;
            }
        }
        var what = result.States + result.Saves == 0 && result.Failed == 0
            ? "Nothing needed renaming: every RetroArch save on the server already has RomM's name."
            : $"{result.States} save state{(result.States == 1 ? "" : "s")} and {result.Saves} save{(result.Saves == 1 ? "" : "s")} now have RomM's names." +
              (result.Failed > 0 ? $"\n\n{result.Failed} could not be renamed and were left as they were: run this again later." : "");
        await ChoiceAsync("Saves renamed", what, "OK");
    }

    // ---------- how buttons are drawn (a setting of this account) ----------

    private static readonly InputSource?[] ButtonStyles = [null, InputSource.Xbox, InputSource.PlayStation, InputSource.Nintendo];

    internal static string StyleName(InputSource? style) => style switch
    {
        InputSource.Xbox => "Xbox",
        InputSource.PlayStation => "PlayStation",
        InputSource.Nintendo => "Nintendo",
        _ => "Automatic",
    };

    /// <summary>The value beside "Button style": the style chosen, or Automatic (which follows the controller used last).</summary>
    internal string ButtonStyleValue() => StyleName(_svc.Settings.ButtonStyleChoice);

    private async Task ChooseButtonStyleAsync()
    {
        var current = _svc.Settings.ButtonStyleChoice;
        var entries = ButtonStyles.Select(s => new MenuEntry(s == current ? "check" : "play", s is null ? "Automatic" : StyleName(s))).ToList();
        var pick = await ShowMenuAsync("Button style", entries,
            "How buttons are named and drawn on screen. Automatic follows the controller you used last (and the keyboard); choose one to always see that style.");
        if (pick < 0) return;
        _svc.Settings.ButtonStyle = ButtonStyles[pick]?.ToString() ?? "";
        _svc.SaveSettings();
        ButtonStyleChanged();
    }
}
