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
                    ? "Installed" + (emulator.IsRetroArch ? $" · {_svc.Emulators.InstalledTargets().Count(t => t.Emulator == emulator && t.Core is not null)} cores" : "")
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

    // ---------- the pad's button style (a setting of this account) ----------

    private static readonly InputSource?[] ButtonStyles = [null, InputSource.Xbox, InputSource.PlayStation, InputSource.Nintendo];

    private static string StyleName(InputSource? style) => style switch
    {
        InputSource.Xbox => "Xbox",
        InputSource.PlayStation => "PlayStation",
        InputSource.Nintendo => "Nintendo",
        _ => "Automatic",
    };

    private string ButtonStyleValue() => ActivePad is { } pad
        ? $"{StyleName(pad.StyleChoice)} · {pad.DisplayName}"
        : "Connect a controller to choose";

    private async Task ChooseButtonStyleAsync()
    {
        if (ActivePad is not { } pad)
        {
            await ChoiceAsync("No controller", "Connect and press a button on the controller whose buttons are labelled wrongly, then choose its style here.", "OK");
            return;
        }
        var entries = ButtonStyles.Select(s => new MenuEntry(s == pad.StyleChoice ? "check" : "play", s is null ? $"Automatic ({StyleName(pad.AutoGlyphs)})" : StyleName(s))).ToList();
        var pick = await ShowMenuAsync("Button style", entries, $"How the buttons of {pad.DisplayName} are named on screen.");
        if (pick < 0) return;
        _svc.Settings.SetControllerStyle(pad.Key, pad.Name, ButtonStyles[pick]);
        _svc.SaveSettings();
    }
}
