using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RommFrontend.Core;

namespace RommFrontend.Desktop;

/// <summary>The application: starts the window for the active account and opens a new one when the account is switched.</summary>
public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>Opens the window for an account. Switching accounts opens a new window with that account's own services.</summary>
    private void Open(IClassicDesktopStyleApplicationLifetime desktop, AppServices services, bool askWhoIsPlaying = false, bool atStart = false, bool emulatorCheckPending = false, string? syncProfileId = null)
    {
        MainWindow? previous = desktop.MainWindow as MainWindow;
        MainWindow window = new(services) { AskWhoIsPlaying = askWhoIsPlaying, CheckAppUpdateAtStart = atStart, EmulatorCheckPending = emulatorCheckPending, SyncProfileId = syncProfileId };
        window.AccountSwitchRequested += (id, fromPicker) => Open(desktop, AppServices.Create(id), emulatorCheckPending: window.EmulatorCheckPending, syncProfileId: fromPicker ? id : null);   // someone was just chosen: no need to ask again, nor to look for an app update again
        window.WhoIsPlayingRequested += () => Open(desktop, AppServices.Create(), askWhoIsPlaying: true);
        desktop.MainWindow = window;
        window.Show();
        previous?.Close();           // its controllers, soundtrack and connection are released
        window.StartControllers();   // after the old window let go of them
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Open(desktop, AppServices.Create(), askWhoIsPlaying: true, atStart: true, emulatorCheckPending: true);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
