using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Library;
using RommFrontend.Core.Stats;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Makes the pictures on the website: the real app, shown on a made-up library (<see cref="DemoLibrary"/>), so there is nothing real
/// in them. It does nothing unless ROMM_WEBSITE_SCREENSHOTS names a folder to write the pictures to:
///
///   ROMM_WEBSITE_SCREENSHOTS=src/RommClient.Web/wwwroot/img/screens dotnet test tests/RommFrontend.Desktop.Tests --filter WebsiteScreenshots
///
/// With ROMM_WEBSITE_REAL_DATA as well, naming the data folder of a real install, the library in the pictures is a copy of that
/// install's (its real platforms, games, descriptions and covers) instead of the made-up one; the people, server address and
/// settings are still the made-up ones, so nothing that names the server or the owner is shown.
/// </summary>
public sealed class WebsiteScreenshots
{
    private static string? OutDir => Environment.GetEnvironmentVariable("ROMM_WEBSITE_SCREENSHOTS") is { Length: > 0 } dir ? dir : null;

    private static string? RealDataDir => Environment.GetEnvironmentVariable("ROMM_WEBSITE_REAL_DATA") is { Length: > 0 } dir ? dir : null;

    private static readonly Lazy<AppServices> Demo = new(() => DemoLibrary.Build(Path.Combine(Path.GetTempPath(), "romm-demo-" + Guid.NewGuid().ToString("N")), RealDataDir));

    private static LibrarySnapshot Snapshot => Demo.Value.Library.Current!;

    private static bool HasCover(RommRom rom) => Directory.GetFiles(Demo.Value.Paths.Covers, rom.Id + ".*").Length > 0;

    private static List<RommRom> RomsOf(RommPlatform platform) =>
        [.. Snapshot.Roms.Where(r => r.PlatformId == platform.Id).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The platform with the most games that have a cover (so its pictures are full).</summary>
    private static RommPlatform FullestPlatform() =>
        Snapshot.Platforms.OrderByDescending(p => RomsOf(p).Count(HasCover)).ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase).First();

    /// <summary>
    /// The platform shown on the Platforms page: the NES in the made-up library, otherwise the fullest of the first few (so the page is
    /// not scrolled and its top tiles are not cut off).
    /// </summary>
    private static RommPlatform PlatformsShowcase() =>
        (RealDataDir is null ? Snapshot.Platforms.FirstOrDefault(p => p.Slug == "nes") : null)
        ?? Snapshot.Platforms.Where(p => TileOf(p) is >= 0 and < 8).OrderByDescending(p => RomsOf(p).Count(HasCover)).FirstOrDefault()
        ?? FullestPlatform();

    /// <summary>The platform whose game list is shown: PlayStation 3 when there is one (its options include game updates), otherwise the fullest.</summary>
    private static RommPlatform GamesPlatform() =>
        Snapshot.Platforms.FirstOrDefault(p => p.Slug == "ps3" && RomsOf(p).Count > 0) ?? FullestPlatform();

    /// <summary>The game highlighted in the list, played and described on the other pictures: Neon Drift Fury in the made-up library, otherwise the first with a cover and a real description.</summary>
    private static RommRom FeaturedGame()
    {
        List<RommRom> roms = RomsOf(GamesPlatform());
        return roms.FirstOrDefault(r => r.Name == "Neon Drift Fury")
            ?? roms.FirstOrDefault(r => HasCover(r) && (r.Summary?.Length ?? 0) >= 80 && Snapshot.Playtime.GetValueOrDefault(r.Id)?.TotalMs > 0)
            ?? roms.FirstOrDefault(r => HasCover(r) && (r.Summary?.Length ?? 0) >= 80)
            ?? roms.FirstOrDefault(HasCover) ?? roms[0];
    }

    /// <summary>Where a platform's tile is on the Platforms page (the page shows them grouped by maker).</summary>
    private static int TileOf(RommPlatform platform) =>
        PlatformGrouping.Group(Snapshot.Platforms).SelectMany(g => g.Platforms).ToList().FindIndex(p => p.Id == platform.Id);

    private static MainWindow Open(bool askWhoIsPlaying = false, int height = 900)
    {
        AppServices svc = Demo.Value;
        MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1600, Height = height, AskWhoIsPlaying = askWhoIsPlaying };
        window.Show();
        window.SetDevice(InputSource.Xbox);   // the pictures show an Xbox pad's buttons (A, B, X, Y...), not keyboard keys
        if (!askWhoIsPlaying) window.ShowMainPages(0);
        Pause();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Lets pictures finish loading (they are read in the background) before the screen is photographed.</summary>
    private static void Pause(int ms = 1200)
    {
        for (int i = 0; i < ms / 25; i++) { Thread.Sleep(25); Settle(); }
    }

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static void Repeat(MainWindow w, InputAction action, int times) => Press(w, Enumerable.Repeat(action, times).ToArray());

    private static void Shot(MainWindow w, string name)
    {
        Pause(400);
        Directory.CreateDirectory(OutDir!);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(OutDir!, name + ".png"));
#pragma warning restore CS0618
    }

    private static void TypeAndDone(MainWindow w, string text)
    {
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    /// <summary>The Platforms page with the highlight moved on by <paramref name="tiles"/> tiles (see <see cref="TileOf"/>).</summary>
    private static MainWindow PlatformsPage(int tiles, int height = 900)
    {
        MainWindow w = Open(height: height);
        w.ShowMainPages(1);
        Pause();
        Repeat(w, InputAction.Right, tiles);
        return w;
    }

    /// <summary>The game list of <see cref="GamesPlatform"/> with <see cref="FeaturedGame"/> highlighted.</summary>
    private static MainWindow GamesOnFeatured(int height = 900)
    {
        // Opened as the Platforms page does when a tile is chosen (pressing Right to reach a tile that is below the window does not get there).
        MainWindow w = Open(height: height);
        w.ShowMainPages(1);
        Pause();
        w.Navigate(new GamesView(Demo.Value, w, GameListSource.ForPlatform(Snapshot, GamesPlatform(), FeaturedGame().Id)));
        Pause();
        return w;
    }

    [Fact] public void Home() => Headless.Run(() => { if (OutDir is null) return; MainWindow w = Open(); Shot(w, "home"); });

    [Fact] public void Platforms() => Headless.Run(() => { if (OutDir is null) return; Shot(PlatformsPage(TileOf(PlatformsShowcase())), "platforms"); });

    /// <summary>
    /// Puts an emulator (and some RetroArch cores) on the made-up install, as empty files, so the pages that list what is installed have something
    /// to show. Taken off again afterwards: the same made-up install is shared by every picture.
    /// </summary>
    private static IDisposable FakeInstalls(params (string Id, string[] Cores)[] installs)
    {
        EmulatorManager emulators = Demo.Value.Emulators;
        List<string> dirs = new();
        foreach ((string? id, string[]? cores) in installs)
        {
            EmulatorDefinition e = RommFrontend.Core.Emulators.EmulatorCatalog.ById(id)!;
            string dir = emulators.InstallDir(e);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, e.ExeNameFor(emulators.Host)), "");
            foreach (string core in cores)
            {
                Directory.CreateDirectory(Path.Combine(dir, "cores"));
                File.WriteAllText(Path.Combine(dir, "cores", core + "." + emulators.Host.LibraryExtension), "");
            }
            dirs.Add(dir);
        }
        return new Cleanup(() => { foreach (string d in dirs) { try { Directory.Delete(d, true); } catch (IOException) { } } });
    }

    /// <summary>Runs an undo action when it is disposed.</summary>
    private sealed class Cleanup(Action undo) : IDisposable { public void Dispose() => undo(); }

    [Fact]
    public void PlatformManager() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        // Mega Drive when the library has it: several RetroArch cores can play it, which shows what the page is for.
        RommPlatform platform = Snapshot.Platforms.FirstOrDefault(p => p.Slug == "genesis") ?? PlatformsShowcase();
        using (IDisposable _ = FakeInstalls(("retroarch", ["genesis_plus_gx_libretro", "picodrive_libretro"])))
        {
            MainWindow w = Open();
            w.ShowMainPages(1);
            Pause();
            w.Navigate(RommFrontend.Desktop.Views.ManagerPages.ForPlatform(Demo.Value, w, platform.Slug, platform.Title));
            Pause(400);
            Shot(w, "platform-manager");
        }
    });

    [Fact]
    public void EmulatorsPage() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        using (IDisposable _ = FakeInstalls(("retroarch", ["genesis_plus_gx_libretro", "snes9x_libretro", "mednafen_saturn_libretro"]), ("duckstation", []), ("dolphin", []), ("cemu", [])))
        {
            MainWindow w = Open();
            w.ShowTab(MainWindow.EmulatorsTab);
            Pause(400);
            Shot(w, "emulators");
        }
    });
    [Fact] public void Collections() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        if (Snapshot.Collections.Count == 0) return;   // a real library with no collections would make an empty page: the picture is left as it was
        MainWindow w = Open();
        w.ShowMainPages(2);
        Pause();
        Shot(w, "collections");
    });

    [Fact] public void Games() => Headless.Run(() => { if (OutDir is null) return; Shot(GamesOnFeatured(), "games"); });

    [Fact]
    public void Options() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = GamesOnFeatured(height: 1080);   // tall enough for the whole list
        Press(w, InputAction.Options);
        Shot(w, "options");

        // The next two are for a PlayStation 3 game (its options end with "Game updates"): without one they are left as they were.
        if (GamesPlatform().Slug != "ps3") return;
        Repeat(w, InputAction.Down, 12);   // down to "Game updates"
        Shot(w, "options-updates");

        // Up to "Emulator options" and into it.
        Repeat(w, InputAction.Up, 3);
        Press(w, InputAction.Accept);
        Shot(w, "emulator-options");
    });

    [Fact]
    public void Playing() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open();
        RommRom game = FeaturedGame();
        RommPlatform platform = GamesPlatform();
        string emulator = Demo.Value.Emulators.GetRequirement(platform.Slug, game.Id)?.Emulator.Name ?? "RetroArch";
        PlayTimeStat? stat = Snapshot.Playtime.GetValueOrDefault(game.Id);
        string played = stat is { TotalMs: > 0 } ? StatsFormat.Duration(stat.TotalMs) : "25h 50m";
        string last = stat is { TotalMs: > 0 } ? StatsFormat.Ago(stat.LastEnd, DateTimeOffset.Now) : "Yesterday";
        PlayingDialog playing = w.BeginPlaying(new PlayingInfo(game.Name ?? "", emulator,
            [platform.DisplayName ?? platform.Name ?? "", emulator, "Resuming where you left off", "Saves sync to your server"], played, last), () => { });
        if (Demo.Value.Cache.GetCoverAsync(game, CancellationToken.None).GetAwaiter().GetResult() is { } cover && RommFrontend.Desktop.Ui.Images.Load(cover, 400) is { } bitmap) playing.SetCover(bitmap);
        playing.Set(PlayingStage.Playing);
        Pause(1500);
        Shot(w, "playing");
        playing.Dispose();
    });

    [Fact]
    public void WhoIsPlayingSyncing() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open(askWhoIsPlaying: true);
        ProfilePickerView picker = w.GetVisualDescendants().OfType<ProfilePickerView>().Single();
        picker.ShowBusy(Demo.Value.Accounts.Accounts[0].Id, () => { });
        Pause(1200);
        Shot(w, "who-syncing");
    });

    [Fact] public void WhoIsPlaying() => Headless.Run(() => { if (OutDir is null) return; Shot(Open(askWhoIsPlaying: true), "who"); });

    [Fact]
    public void SettingsPage() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open();
        w.ShowTab(MainWindow.SettingsTab);
        Pause(400);
        Shot(w, "settings");
    });

    [Fact]
    public void Update() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open();
        UpdateInfo info = new("1.1.0", "RomM Client v1.1.0",
            "## What's new\n- Send feedback or report a problem from the About page. You see exactly what is sent first.\n- Game updates for PlayStation 3, from Sony or from your RomM server.\n" +
            "- Downloadable content for PSP games kept with the game on your server.\n- Choose who is playing when the app starts, even with one account.\n\n## Fixes\n- The Discord status names the emulator without repeating the platform.\n- Long lists scroll on short windows.",
            DateTimeOffset.UtcNow.AddHours(-3), false, "RommClient-Setup-1.1.0.exe", "https://example.org/x.exe", 16 * 1024 * 1024, "https://example.test/SHA256SUMS.txt");
        _ = new UpdateFlow(Demo.Value, w, _ => Task.FromResult<UpdateInfo?>(info)).CheckAsync(askedByUser: true);
        Pause(500);
        Shot(w, "update");
    });

    /// <summary>A web handler that accepts every request, as the reports API would.</summary>
    private sealed class Accepting : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{Guid.NewGuid()}}"}""", Encoding.UTF8, "application/json") });
    }

    /// <summary>A pad probe with a single pad attached.</summary>
    private sealed class OnePad(RommFrontend.Core.Emulators.GamepadInfo pad) : RommFrontend.Desktop.Input.IPadProbe
    {
        public IReadOnlyList<RommFrontend.Core.Emulators.GamepadInfo> Attached => [pad];
        public RommFrontend.Core.Emulators.GamepadInfo? Active => pad;
        public IReadOnlySet<RommFrontend.Core.Controllers.PadControl> Pressed(RommFrontend.Core.Emulators.GamepadInfo p) => new HashSet<RommFrontend.Core.Controllers.PadControl>();
        public bool NavigationEnabled { set { } }
    }

    /// <summary>The controller screen for a platform, with an Xbox pad (the platform's controller on the left, the pad's buttons chosen for it).</summary>
    [Fact]
    public void ControllerMapping() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        AppServices svc = Demo.Value;
        GamepadInfo pad = new("Xbox Wireless Controller", RommFrontend.Core.Emulators.GamepadFamily.Xbox, 0x045E, 0x0B12);
        ControllerConfigDialog dialog = new(svc, "snes", "Super Nintendo", new OnePad(pad), InputSource.Xbox, "RetroArch");
        dialog.Handle(InputAction.Down);
        dialog.Handle(InputAction.Down);
        Window window = new() { Width = 1600, Height = 900, Content = new Grid { Background = Avalonia.Media.Brushes.Black, Children = { dialog } } };
        window.Show();
        Pause(400);
        Directory.CreateDirectory(OutDir!);
#pragma warning disable CS0618
        window.CaptureRenderedFrame()?.Save(Path.Combine(OutDir!, "controller.png"));
#pragma warning restore CS0618
        window.Close();
    });

    /// <summary>The screen that lists the emulators with a newer build, ticked, ready to be updated.</summary>
    [Fact]
    public void EmulatorUpdates() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open();
        static RommFrontend.Core.Emulators.EmulatorUpdate Newer(string id, string? core, string label, int daysAgo) =>
            new(core is null ? id : id + "/" + core, RommFrontend.Core.Emulators.EmulatorCatalog.ById(id)!, core,
                new RommFrontend.Core.Emulators.LatestBuild("https://example.org/" + id, id + ".zip", DateTimeOffset.Now.AddDays(-daysAgo), label), DateTimeOffset.Now.AddDays(-60));
        using (EmulatorUpdatesDialog dialog = w.BeginEmulatorUpdates(
        [
            Newer("duckstation", null, "v0.1-10100", 3), Newer("dolphin", null, "2603", 9),
            Newer("retroarch", "gambatte_libretro", "v1.22.2", 1), Newer("cemu", null, "v2.6", 12),
        ]))
        {
            Pause(400);
            Shot(w, "emulator-updates");
        }
    });

    /// <summary>The turning sign beside the account while the emulators are looked at for updates.</summary>
    [Fact]
    public void CheckingEmulators() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        MainWindow w = Open();
        w.BeginEmulatorCheck();
        Pause(300);
        Shot(w, "checking");
        w.EndEmulatorCheck();
    });

    /// <summary>The first step of "Report a problem".</summary>
    [Fact]
    public void ReportAProblem() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        AppServices svc = Demo.Value;
        svc.Reports = new ReportService(svc.Settings, svc.Activity, null, new HttpClient(new Accepting()))
        {
            ClientOverride = () => new RommClient.Contracts.ClientInfo { AppVersion = "1.0.0", Os = "Windows 11", Architecture = "X64" },
        };
        MainWindow w = Open();
        _ = new ReportingFlow(svc, w).ProblemAsync();
        Pause(400);
        Shot(w, "report");
    });

    [Fact]
    public void FeedbackReview() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        AppServices svc = Demo.Value;
        svc.Reports = new ReportService(svc.Settings, svc.Activity, null, new HttpClient(new Accepting()))
        {
            ClientOverride = () => new RommClient.Contracts.ClientInfo { AppVersion = "1.0.0", Os = "Windows 11", Architecture = "X64" },   // not this computer's
        };
        MainWindow w = Open();
        _ = new ReportingFlow(svc, w).FeedbackAsync();
        Pause(300);
        Press(w, InputAction.Accept);   // 5 · Great
        TypeAndDone(w, "Love the Home page. It would be great to see my collections there too.");
        Press(w, InputAction.Accept);   // no reply wanted
        Shot(w, "feedback");
    });
}
