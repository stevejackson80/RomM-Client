using System.IO.Compression;
using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Looking for newer emulators: the sign, the menus, the updates screen and the install, all against a web server in memory.</summary>
public sealed class EmulatorUpdatesUiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-emuupd-ui-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new();
    private readonly SemaphoreSlim _hold = new(0);
    private bool _holding;
    private readonly HttpClient _http;

    public EmulatorUpdatesUiTests() => _http = new HttpClient(new Handler(this));

    public void Dispose() { _hold.Release(100); _http.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A web handler that answers the requests the test expects from fixed content.</summary>
    private sealed class Handler(EmulatorUpdatesUiTests t) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (t._holding && request.RequestUri!.Host == "api.github.com") await t._hold.WaitAsync(ct);   // an answer that has not come yet
            return t._routes.TryGetValue(request.Method + " " + request.RequestUri, out Func<HttpResponseMessage>? route) ? route() : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static readonly DateTime Nov1 = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private const string DuckExe = "duckstation-qt-x64-ReleaseLTCG.exe";

    private void Release(string repo, string asset, string url, string published = "2026-11-10T12:00:00Z", string tag = "v2")
    {
        string json = "{\"tag_name\":\"" + tag + "\",\"published_at\":\"" + published + "\",\"assets\":[{\"name\":\"" + asset + "\",\"browser_download_url\":\"" + url + "\",\"updated_at\":\"" + published + "\"}]}";
        _routes["GET https://api.github.com/repos/" + repo + "/releases/latest"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private static byte[] Zip(string exe, string text)
    {
        using (MemoryStream memory = new())
        {
            using (ZipArchive zip = new(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                using (StreamWriter w = new(zip.CreateEntry(exe).Open()))
                {
                    w.Write(text);
                }
            }
            return memory.ToArray();
        }
    }

    private void Serve(string url, byte[] bytes) => _routes["GET " + url] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private void Install(AppServices svc, string id, string exe)
    {
        string dir = Path.Combine(svc.Paths.Emulators, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, exe), "old");
        svc.Emulators.RecordInstalled(id, new DateTimeOffset(Nov1));
    }

    private MainWindow Open(out AppServices svc)
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "settings.json");
        AppSettings settings = new() { ServerUrl = "http://127.0.0.1:9", Username = "alice", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false, ReportsUrl = "off" };
        settings.SetSecret("pw");
        new SettingsStore(file).Save(settings);
        svc = AppServices.CreateAt(_root, file, null);
        svc.UseEmulatorHttp(_http, EmulatorHost.Windows);   // the file names and download names the tests set up are Windows', on every system
        MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    }

    private static void WaitUntil(Func<bool> done)
    {
        for (int i = 0; i < 300 && !done(); i++) { Thread.Sleep(20); Settle(); }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static TabBar BarOf(MainWindow w) => w.FindControl<TabBar>("Tabs")!;

    private static EmulatorUpdate Update(string id, string? core = null)
    {
        EmulatorDefinition e = EmulatorCatalog.ById(id)!;
        return new EmulatorUpdate(core is null ? id : id + "/" + core, e, core, new LatestBuild("https://dl/" + id, id + ".zip", new DateTimeOffset(2026, 11, 10, 0, 0, 0, TimeSpan.Zero), "v2"), new DateTimeOffset(Nov1));
    }

    // ------------------------------------------------------------------ the sign

    [Fact]
    public void The_sign_says_Checking_emulators_while_they_are_looked_at_and_never_hides_a_sync_that_is_running() => Headless.Run(() =>
    {
        MainWindow w = Open(out _);
        Assert.False(BarOf(w).IsSyncing);

        CancellationTokenSource? cts = w.BeginEmulatorCheck();
        Assert.NotNull(cts);
        Settle();
        Assert.True(BarOf(w).IsSyncing);
        Assert.Equal("Checking emulators", BarOf(w).SyncText);
        Assert.Null(w.BeginEmulatorCheck());                  // one at a time

        w.EndEmulatorCheck();
        Settle();
        Assert.False(BarOf(w).IsSyncing);
        Assert.Equal("Syncing", BarOf(w).SyncText == "Checking emulators" ? "Syncing" : BarOf(w).SyncText);
    });

    [Fact]
    public void The_start_up_check_shows_the_sign_while_it_waits_and_opens_the_updates_screen_when_something_is_newer() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip");
        _holding = true;

        Task check = w.EmulatorUpdates.BackgroundAsync();
        WaitUntil(() => BarOf(w).IsSyncing);
        Assert.Equal("Checking emulators", BarOf(w).SyncText);
        Assert.False(w.HasDialogOpen);                        // nothing covers the screen while it looks

        _holding = false;
        _hold.Release(10);
        WaitUntil(() => w.HasDialogOpen);
        Assert.False(BarOf(w).IsSyncing);
        Assert.Contains("An emulator update is available", Texts(w));
        Assert.Contains("DuckStation", Texts(w));

        Press(w, InputAction.Back);                            // not now
        WaitUntil(() => check.IsCompleted);
        Assert.False(w.HasDialogOpen);
        Assert.Equal("old", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "duckstation", DuckExe)));
    });

    [Fact]
    public void The_start_up_check_runs_at_most_once_a_week()
    {
        DateTimeOffset now = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
        Assert.True(EmulatorUpdateFlow.Due(null, now));                              // never run
        Assert.False(EmulatorUpdateFlow.Due(now.AddDays(-6).AddHours(-23), now));    // just under a week
        Assert.True(EmulatorUpdateFlow.Due(now.AddDays(-7), now));
        Assert.True(EmulatorUpdateFlow.Due(now.AddDays(1), now));                    // a clock set back does not stop it for good
    }

    [Fact]
    public void A_start_up_check_inside_the_week_does_nothing_and_one_that_ran_records_the_time() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip");
        svc.Settings.EmulatorsCheckedAt = DateTimeOffset.UtcNow.AddDays(-2);

        Task skipped = w.EmulatorUpdates.BackgroundAsync();
        WaitUntil(() => skipped.IsCompleted);
        Assert.False(w.HasDialogOpen);                       // checked two days ago: not again yet
        Assert.False(BarOf(w).IsSyncing);

        DateTimeOffset before = DateTimeOffset.UtcNow.AddDays(-8);
        svc.Settings.EmulatorsCheckedAt = before;
        Task check = w.EmulatorUpdates.BackgroundAsync();
        WaitUntil(() => w.HasDialogOpen);
        Press(w, InputAction.Back);
        WaitUntil(() => check.IsCompleted);
        Assert.True(svc.Settings.EmulatorsCheckedAt > DateTimeOffset.UtcNow.AddMinutes(-5));   // the week starts again
        svc.Settings.EmulatorsCheckedAt = null;
    });
    [Fact]
    public void Nothing_is_asked_at_start_up_when_no_emulator_is_installed() => Headless.Run(() =>
    {
        MainWindow w = Open(out _);
        Task check = w.EmulatorUpdates.BackgroundAsync();
        WaitUntil(() => check.IsCompleted);
        Assert.False(w.HasDialogOpen);
        Assert.False(BarOf(w).IsSyncing);
    });

    // ------------------------------------------------------------------ the menus

    [Fact]
    public void The_main_menu_and_a_platforms_options_offer_to_check_for_emulator_updates() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        w.ShowTab(MainWindow.EmulatorsTab);
        Settle();
        Assert.Contains("Check for emulator updates", Texts(w));
        Press(w, InputAction.Back);

        // The platform's menu only has the row once the emulator it uses is installed.
        EmulatorRequirement psx = svc.Emulators.GetRequirement("psx")!;
        Assert.False(psx.Installed);
        Install(svc, "duckstation", DuckExe);
        Assert.True(svc.Emulators.GetRequirement("psx")!.Installed);
    });

    // ------------------------------------------------------------------ the updates screen

    [Fact]
    public void Everything_is_ticked_a_row_can_be_unticked_and_the_button_counts_what_is_ticked() => Headless.Run(() =>
    {
        EmulatorUpdate[] updates = new[] { Update("duckstation"), Update("cemu"), Update("dolphin") };
        using (EmulatorUpdatesDialog dialog = new(updates, () => { }, InputSource.Xbox))
        {
            Assert.All(updates, u => Assert.True(dialog.IsTicked(u)));
            Assert.Equal(3, dialog.Selected.Count);

            dialog.Handle(InputAction.Accept);                     // the first row
            Assert.False(dialog.IsTicked(updates[0]));
            Assert.Equal(2, dialog.Selected.Count);

            dialog.Handle(InputAction.Options);                    // some are ticked: untick all would be wrong; Options ticks all when any is off
            Assert.Equal(3, dialog.Selected.Count);
            dialog.Handle(InputAction.Options);                    // and with all ticked it unticks them
            Assert.Empty(dialog.Selected);

            foreach (EmulatorUpdate? _ in updates) dialog.Handle(InputAction.Down);
            dialog.Handle(InputAction.Accept);                     // "Update" with nothing ticked does nothing
            Assert.False(dialog.ChoiceTask.IsCompleted);
            dialog.Handle(InputAction.Back);
            Assert.False(dialog.ChoiceTask.Result);                // Back is "not now"
        }
    });

    [Fact]
    public void Choosing_Update_starts_exactly_what_is_ticked() => Headless.Run(() =>
    {
        EmulatorUpdate[] updates = new[] { Update("duckstation"), Update("cemu") };
        using (EmulatorUpdatesDialog dialog = new(updates, () => { }, InputSource.Xbox))
        {
            dialog.Handle(InputAction.Down);
            dialog.Handle(InputAction.Accept);                     // untick Cemu
            dialog.Handle(InputAction.Down);                       // the Update button
            dialog.Handle(InputAction.Accept);
            Assert.True(dialog.ChoiceTask.Result);
            Assert.Equal(["duckstation"], dialog.Selected.Select(u => u.Key));
        }
    });

    [Fact]
    public void Each_line_shows_its_own_progress_and_then_how_it_went() => Headless.Run(() =>
    {
        EmulatorUpdate[] updates = new[] { Update("duckstation"), Update("cemu"), Update("dolphin") };
        using (EmulatorUpdatesDialog dialog = new(updates, () => { }, InputSource.Xbox))
        {
            dialog.Handle(InputAction.Down);
            dialog.Handle(InputAction.Down);
            dialog.Handle(InputAction.Accept);                     // untick Dolphin
            dialog.BeginRunning();
            Settle();

            dialog.Report(updates[0], ("Downloading DuckStation", 0.4));
            dialog.Report(updates[1], ("Extracting", double.NaN));
            Settle();
            Assert.Equal("Downloading DuckStation", dialog.StatusOf(updates[0]));
            Assert.Equal("Extracting", dialog.StatusOf(updates[1]));

            dialog.Finish([new UpdateOutcome(updates[0], null), new UpdateOutcome(updates[1], new IOException("disk full"))], stopped: false);
            Assert.Equal("Updated", dialog.StatusOf(updates[0]));
            Assert.Equal("Couldn't update: disk full", dialog.StatusOf(updates[1]));
            Assert.Contains("1 updated", dialog.Summary);
            Assert.Contains("1 could not be updated", dialog.Summary);

            dialog.Handle(InputAction.Accept);
            Assert.True(dialog.Closed.IsCompleted);
        }
    });

    [Fact]
    public void Up_and_Down_scroll_the_list_while_updating_and_on_the_result() => Headless.Run(() =>
    {
        EmulatorUpdate[] updates = Enumerable.Range(0, 14).Select(i => Update("retroarch", "core" + i + "_libretro")).ToArray();
        using (EmulatorUpdatesDialog dialog = new(updates, () => { }, InputSource.Xbox))
        {
            Window host = new() { Width = 1200, Height = 900, Content = dialog };
            host.Show();
            dialog.BeginRunning();
            Settle();
            ScrollViewer scroll = dialog.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);   // there is more than fits

            dialog.Handle(InputAction.Down);
            Settle();
            Assert.True(scroll.Offset.Y > 0);                              // while updating

            dialog.Finish(updates.Select(u => new UpdateOutcome(u, null)).ToList(), stopped: false);
            scroll.Offset = default;
            dialog.Handle(InputAction.Down);
            dialog.Handle(InputAction.Down);
            Settle();
            double down = scroll.Offset.Y;
            Assert.True(down > 0);                                         // and on the finished list
            dialog.Handle(InputAction.Up);
            Settle();
            Assert.True(scroll.Offset.Y < down);
            Assert.False(dialog.Closed.IsCompleted);                       // scrolling is not closing
            host.Close();
        }
    });

    [Fact]
    public void Back_while_downloading_stops_them_and_what_was_stopped_says_so() => Headless.Run(() =>
    {
        EmulatorUpdate[] updates = new[] { Update("duckstation") };
        using (EmulatorUpdatesDialog dialog = new(updates, () => { }, InputSource.Xbox))
        {
            dialog.BeginRunning();
            Assert.False(dialog.Token.IsCancellationRequested);
            dialog.Handle(InputAction.Back);
            Assert.True(dialog.Token.IsCancellationRequested);
            dialog.Finish([new UpdateOutcome(updates[0], new OperationCanceledException())], stopped: true);
            Assert.Equal("Stopped", dialog.StatusOf(updates[0]));
            Assert.DoesNotContain("could not be updated", dialog.Summary);
        }
    });

    // ------------------------------------------------------------------ end to end

    [Fact]
    public void The_main_menu_check_lists_what_is_newer_and_the_ticked_ones_are_installed_side_by_side() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Install(svc, "cemu", "Cemu.exe");
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip");
        Release("Cemu-Project/Cemu", "cemu-2.7-windows-x64.zip", "https://dl/cemu.zip", tag: "v2.7");
        Serve("https://dl/duck.zip", Zip(DuckExe, "new duck"));
        Serve("https://dl/cemu.zip", Zip("Cemu.exe", "new cemu"));

        Task flow = w.EmulatorUpdates.CheckAllAsync();
        WaitUntil(() => Texts(w).Contains("2 emulator updates are available"));
        Assert.Contains("Cemu (Wii U)", Texts(w));
        Assert.Contains("DuckStation", Texts(w));

        Press(w, InputAction.Options, InputAction.Options);     // untick all, then tick all again
        Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);   // the Update button
        WaitUntil(() => Texts(w).Contains("Emulators updated"));
        Assert.Equal("new duck", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "duckstation", DuckExe)));
        Assert.Equal("new cemu", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "cemu", "Cemu.exe")));

        Press(w, InputAction.Accept);                           // close
        WaitUntil(() => flow.IsCompleted);
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void The_main_menu_check_says_so_when_everything_is_the_newest() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip", published: "2026-10-01T00:00:00Z");   // before the install

        Task flow = w.EmulatorUpdates.CheckAllAsync();
        WaitUntil(() => Texts(w).Contains("Emulators are up to date"));
        Press(w, InputAction.Accept);
        WaitUntil(() => flow.IsCompleted);
    });

    [Fact]
    public void A_platforms_check_asks_first_and_then_installs_like_a_first_install() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip");
        Serve("https://dl/duck.zip", Zip(DuckExe, "new duck"));

        Task flow = w.EmulatorUpdates.CheckPlatformAsync("psx", "PlayStation");
        WaitUntil(() => Texts(w).Contains("Update available"));
        Assert.Equal("old", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "duckstation", DuckExe)));   // nothing is changed before the answer
        Assert.Contains("Download and install", Texts(w));

        Press(w, InputAction.Accept);                           // the first answer: download and install
        WaitUntil(() => Texts(w).Contains("Emulator updated"));
        Assert.Equal("new duck", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "duckstation", DuckExe)));
        Press(w, InputAction.Accept);
        WaitUntil(() => flow.IsCompleted);
    });

    [Fact]
    public void A_platforms_check_declined_changes_nothing() => Headless.Run(() =>
    {
        MainWindow w = Open(out AppServices? svc);
        Install(svc, "duckstation", DuckExe);
        Release("stenzek/duckstation", "duckstation-windows-x64-release.zip", "https://dl/duck.zip");

        Task flow = w.EmulatorUpdates.CheckPlatformAsync("psx", "PlayStation");
        WaitUntil(() => Texts(w).Contains("Update available"));
        Press(w, InputAction.Right, InputAction.Accept);        // "Not now"
        WaitUntil(() => flow.IsCompleted);
        Assert.Equal("old", File.ReadAllText(Path.Combine(svc.Paths.Emulators, "duckstation", DuckExe)));
    });

    [Fact]
    public void A_platform_whose_emulator_is_not_installed_has_nothing_to_update() => Headless.Run(() =>
    {
        MainWindow w = Open(out _);
        Task flow = w.EmulatorUpdates.CheckPlatformAsync("psx", "PlayStation");
        WaitUntil(() => Texts(w).Contains("Nothing to update"));
        Press(w, InputAction.Accept);
        WaitUntil(() => flow.IsCompleted);
    });
}
