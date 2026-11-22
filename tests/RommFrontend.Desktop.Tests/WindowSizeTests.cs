using Avalonia.Headless;
using RommFrontend.Core;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for window size.</summary>
public sealed class WindowSizeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-window-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private MainWindow Open(double width, double height)
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "settings.json");
        AppSettings s = new() { ServerUrl = "http://127.0.0.1:9", Username = "alice", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false, ReportsUrl = "off", WindowWidth = width, WindowHeight = height };
        s.SetSecret("pw");
        new SettingsStore(file).Save(s);
        AppServices svc = AppServices.CreateAt(_root, file, null);
        MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput()));
        window.Show();
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        return window;
    }

    [Fact]
    public void A_window_opens_at_the_size_it_was_left_and_a_new_size_is_saved() => Headless.Run(() =>
    {
        MainWindow w = Open(1300, 800);
        Assert.Equal(1300, w.Width);
        Assert.Equal(800, w.Height);
        Assert.Equal(Avalonia.Controls.WindowStartupLocation.CenterScreen, w.WindowStartupLocation);   // a window starts in the middle of the screen

        w.Width = 1250;
        w.Height = 820;
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
        w.SaveWindowSize();
        AppSettings saved = new SettingsStore(Path.Combine(_root, "settings.json")).Load();
        Assert.Equal(1250, saved.WindowWidth);
        Assert.Equal(820, saved.WindowHeight);
    });

    [Fact]
    public void A_window_with_no_saved_size_keeps_its_built_in_size() => Headless.Run(() =>
    {
        MainWindow w = Open(0, 0);
        Assert.Equal(1440, w.Width);
        Assert.Equal(900, w.Height);
    });
}
