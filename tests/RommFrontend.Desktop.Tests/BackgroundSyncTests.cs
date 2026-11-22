using System.Net;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Syncing the library runs in the background: a turning icon and "Syncing" in the top bar, and nothing covering the screen.</summary>
public sealed class BackgroundSyncTests : IDisposable
{
    /// <summary>A server that holds every request until it is told to answer (with an error), so a sync can be watched while it runs.</summary>
    private sealed class HoldingServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Url { get; }
        public int Requests;

        public HoldingServer()
        {
            int port = new Random().Next(20000, 40000);
            while (true)
            {
                try { _listener.Prefixes.Clear(); _listener.Prefixes.Add($"http://127.0.0.1:{port}/"); _listener.Start(); break; }
                catch (HttpListenerException) { port++; }
            }
            Url = $"http://127.0.0.1:{port}";
            _ = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); } catch { return; }
                    Interlocked.Increment(ref Requests);
                    _ = Task.Run(async () =>
                    {
                        try { await _release.Task; context.Response.StatusCode = 500; context.Response.Close(); } catch { }
                    });
                }
            });
        }

        public void Answer() => _release.TrySetResult();

        public void Dispose() { _release.TrySetResult(); try { _listener.Close(); } catch { } }
    }

    /// <summary>A server with an empty library that answers every sync request properly, so a sync can run to the end.</summary>
    private sealed class EmptyLibraryServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        public string Url { get; }

        public EmptyLibraryServer()
        {
            int port = new Random().Next(40000, 60000);
            while (true)
            {
                try { _listener.Prefixes.Clear(); _listener.Prefixes.Add($"http://127.0.0.1:{port}/"); _listener.Start(); break; }
                catch (HttpListenerException) { port++; }
            }
            Url = $"http://127.0.0.1:{port}";
            _ = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); } catch { return; }
                    string path = context.Request.Url!.AbsolutePath;
                    string body = path.StartsWith("/api/token") ? """{"access_token":"tok","token_type":"bearer"}"""
                        : path.StartsWith("/api/roms") ? """{"items":[],"total":0,"limit":50,"offset":0}"""
                        : path.StartsWith("/api/users/me") ? """{"id":1,"username":"alice"}"""
                        : path.StartsWith("/api/stats") ? "{}"
                        : path.StartsWith("/api/devices") ? """{"device_id":"device-1","id":"device-1"}"""
                        : "[]";
                    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(body);
                    context.Response.ContentType = "application/json";
                    context.Response.OutputStream.Write(bytes);
                    context.Response.Close();
                }
            });
        }

        public void Dispose() { try { _listener.Close(); } catch { } }
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-sync-ui-" + Guid.NewGuid().ToString("N"));
    private readonly HoldingServer _server = new();

    public void Dispose() { _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private MainWindow Open(string? serverUrl = null)
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "settings.json");
        AppSettings settings = new() { ServerUrl = serverUrl ?? _server.Url, Username = "alice", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false, ReportsUrl = "off" };
        settings.SetSecret("pw");
        new SettingsStore(file).Save(settings);
        AppServices svc = AppServices.CreateAt(_root, file, null);
        MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    }

    private static void WaitUntil(Func<bool> done)
    {
        for (int i = 0; i < 250 && !done(); i++) { Thread.Sleep(20); Settle(); }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static TabBar BarOf(MainWindow w) => w.FindControl<TabBar>("Tabs")!;

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    [Fact]
    public void A_sync_shows_a_turning_icon_and_the_word_Syncing_in_the_top_bar_without_covering_the_screen() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Assert.False(BarOf(w).IsSyncing);
        Assert.DoesNotContain("Syncing", Texts(w));

        Task sync = w.SyncAsync(silentOnFailure: true);
        Settle();
        WaitUntil(() => _server.Requests > 0);

        Assert.True(w.IsSyncing);
        Assert.True(BarOf(w).IsSyncing);
        Assert.Contains("Syncing", Texts(BarOf(w)));
        Assert.False(w.HasDialogOpen);                       // nothing covers the screen: the app can be used meanwhile

        _server.Answer();
        WaitUntil(() => sync.IsCompleted);
        Assert.False(w.IsSyncing);
        Assert.False(BarOf(w).IsSyncing);                    // a failure at start-up is quiet
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void Choosing_who_is_playing_syncs_their_library_under_their_picture_before_the_home_page() => Headless.Run(() =>
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "settings.json");
        AppSettings settings = new() { ServerUrl = _server.Url, Username = "alice", AutoSyncOnStart = true, CheckForUpdates = false, Fullscreen = false, ReportsUrl = "off" };
        settings.SetSecret("pw");
        new SettingsStore(file).Save(settings);
        AppServices svc = AppServices.CreateAt(_root, file, null);
        MainWindow w = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900, AskWhoIsPlaying = true };
        w.Show();
        Settle();
        ProfilePickerView picker = w.GetVisualDescendants().OfType<RommFrontend.Desktop.Views.ProfilePickerView>().Single();
        Assert.False(picker.IsBusy);
        Assert.False(BarOf(w).IsVisible);                    // still on "Who's playing?"

        Press(w, InputAction.Accept);
        WaitUntil(() => _server.Requests > 0);
        Assert.True(picker.IsBusy);                          // their picture is covered by the turning sign, the rest faded
        Assert.True(w.IsSyncing);
        Assert.False(BarOf(w).IsVisible);                    // the home page waits for the sync

        _server.Answer();
        WaitUntil(() => BarOf(w).IsVisible);
        Assert.True(BarOf(w).IsVisible);                     // the sync is over: the home page opens
        Assert.False(w.IsSyncing);
        Assert.Empty(w.GetVisualDescendants().OfType<RommFrontend.Desktop.Views.ProfilePickerView>());
    });

    [Fact]
    public void A_sync_that_finishes_leaves_no_Syncing_sign_even_though_its_last_progress_report_arrives_afterwards() => Headless.Run(() =>
    {
        using (EmptyLibraryServer ok = new())
        {
            MainWindow w = Open(ok.Url);
            Task sync = w.SyncAsync(silentOnFailure: false);
            WaitUntil(() => sync.IsCompleted);
            Assert.Contains(w.Services.Activity.Recent(), l => l.Contains("Synced the library"));   // it really ran to the end

            // Progress reports are delivered to the screen after they are made: let the last ones arrive (they once switched the sign back on for good).
            for (int i = 0; i < 20; i++) { Thread.Sleep(20); Settle(); }
            Assert.False(w.IsSyncing);
            Assert.False(BarOf(w).IsSyncing);
            Assert.DoesNotContain("Syncing", Texts(BarOf(w)));

            w.OnSyncStatus("Synced 0 platforms, 0 games.");           // a report that arrives later still
            Settle();
            Assert.False(BarOf(w).IsSyncing);
            Assert.False(w.HasDialogOpen);
        }
    });

    [Fact]
    public void A_progress_report_only_changes_the_tooltip_and_never_shows_the_sign() => Headless.Run(() =>
    {
        TabBar bar = new();
        bar.SetSyncStage("Fetching games… 10/20");
        Assert.False(bar.IsSyncing);                              // not syncing: a late report does nothing

        bar.SetSyncing(true);
        bar.SetSyncStage("Fetching games… 10/20");
        Assert.True(bar.IsSyncing);
        bar.SetSyncing(false);
        bar.SetSyncStage("Synced 3 platforms, 40 games.");
        Assert.False(bar.IsSyncing);
    });

    [Fact]
    public void Asking_again_while_a_sync_is_running_joins_it() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task first = w.SyncAsync(silentOnFailure: true);
        Task second = w.SyncAsync(silentOnFailure: false);
        Assert.Same(first, second);
        _server.Answer();
        WaitUntil(() => first.IsCompleted);
    });

    [Fact]
    public void A_sync_the_player_asked_for_that_fails_says_so_and_the_icon_is_gone_by_then() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task sync = w.SyncAsync(silentOnFailure: false);
        _server.Answer();
        WaitUntil(() => Texts(w).Contains("Sync failed"));
        Assert.Contains("Sync failed", Texts(w));
        Assert.False(BarOf(w).IsSyncing);
        Press(w, InputAction.Accept);                        // OK
        WaitUntil(() => sync.IsCompleted);
    });

    [Fact]
    public void Clicking_the_icon_asks_and_stopping_ends_the_sync_quietly() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task sync = w.SyncAsync(silentOnFailure: false);
        WaitUntil(() => _server.Requests > 0);

        _ = w.StopSyncAsync();
        Settle();
        Assert.Contains("Stop syncing?", Texts(w));
        Press(w, InputAction.Right, InputAction.Accept);     // Stop
        WaitUntil(() => sync.IsCompleted);

        Assert.False(w.IsSyncing);
        Assert.False(BarOf(w).IsSyncing);
        Assert.DoesNotContain("Sync failed", Texts(w));      // stopping is not a failure
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void Keeping_on_syncing_leaves_it_running() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Task sync = w.SyncAsync(silentOnFailure: true);
        WaitUntil(() => _server.Requests > 0);
        _ = w.StopSyncAsync();
        Settle();
        Press(w, InputAction.Accept);                        // Keep syncing
        Assert.True(w.IsSyncing);
        _server.Answer();
        WaitUntil(() => sync.IsCompleted);
    });

    [Fact]
    public void A_picture_of_the_top_bar_while_syncing() => Headless.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("ROMM_CONTROLLER_SCREENSHOT") is not { Length: > 0 } dir) return;
        MainWindow w = Open();
        Task sync = w.SyncAsync(silentOnFailure: true);
        WaitUntil(() => _server.Requests > 0);
        Settle();
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, "syncing-top-bar.png"));
#pragma warning restore CS0618
        _server.Answer();
        WaitUntil(() => sync.IsCompleted);
    });

    [Fact]
    public void An_empty_library_says_it_is_syncing_instead_of_asking_for_a_sync() => Headless.Run(() =>
    {
        MainWindow w = Open();
        Assert.Contains(Texts(w), t => t.StartsWith("No games yet"));

        Task sync = w.SyncAsync(silentOnFailure: true);
        Settle();
        Assert.Contains(Texts(w), t => t.StartsWith("Syncing your library"));

        _server.Answer();
        WaitUntil(() => sync.IsCompleted);
        Assert.Contains(Texts(w), t => t.StartsWith("No games yet"));   // the sync found nothing: back to the usual words
    });
}
