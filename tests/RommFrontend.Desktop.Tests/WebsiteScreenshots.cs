using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>
/// Makes the pictures on the website: the real app, shown on a made-up library (<see cref="DemoLibrary"/>), so there is nothing real
/// in them. It does nothing unless ROMM_WEBSITE_SCREENSHOTS names a folder to write the pictures to:
///
///   ROMM_WEBSITE_SCREENSHOTS=src/RommClient.Web/wwwroot/img/screens dotnet test tests/RommFrontend.Desktop.Tests --filter WebsiteScreenshots
/// </summary>
public sealed class WebsiteScreenshots
{
    private static string? OutDir => Environment.GetEnvironmentVariable("ROMM_WEBSITE_SCREENSHOTS") is { Length: > 0 } dir ? dir : null;

    private static readonly Lazy<AppServices> Demo = new(() => DemoLibrary.Build(Path.Combine(Path.GetTempPath(), "romm-demo-" + Guid.NewGuid().ToString("N"))));

    private static MainWindow Open(bool askWhoIsPlaying = false, int height = 900)
    {
        var svc = Demo.Value;
        var window = new MainWindow(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1600, Height = height, AskWhoIsPlaying = askWhoIsPlaying };
        window.Show();
        window.SetDevice(InputSource.Xbox);   // the pictures show an Xbox pad's buttons (A, B, X, Y...), not keyboard keys
        if (!askWhoIsPlaying) window.ShowMainPages(0);
        Pause();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Lets pictures finish loading (they are read in the background) before the screen is photographed.</summary>
    private static void Pause(int ms = 1200)
    {
        for (var i = 0; i < ms / 25; i++) { Thread.Sleep(25); Settle(); }
    }

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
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
        var keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    /// <summary>The Platforms page with the highlight moved on by <paramref name="tiles"/> (Xbox 360, NES, SNES, N64, GBA, GameCube, Wii, Genesis, Dreamcast, PS1, PS2, PS3, PSP).</summary>
    private static MainWindow PlatformsPage(int tiles, int height = 900)
    {
        var w = Open(height: height);
        w.ShowMainPages(1);
        Pause();
        Repeat(w, InputAction.Right, tiles);
        return w;
    }

    private const int Ps3 = 11;

    /// <summary>PlayStation 3's game list with Neon Drift Fury highlighted.</summary>
    private static MainWindow GamesOnNeonDrift(int height = 900)
    {
        var w = PlatformsPage(Ps3, height);
        Press(w, InputAction.Accept);
        Pause();
        Repeat(w, InputAction.Down, 4);
        return w;
    }

    [Fact] public void Home() => Headless.Run(() => { if (OutDir is null) return; var w = Open(); Shot(w, "home"); });

    [Fact] public void Platforms() => Headless.Run(() => { if (OutDir is null) return; Shot(PlatformsPage(tiles: 2), "platforms"); });

    [Fact] public void Collections() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        var w = Open();
        w.ShowMainPages(2);
        Pause();
        Shot(w, "collections");
    });

    [Fact] public void Games() => Headless.Run(() => { if (OutDir is null) return; Shot(GamesOnNeonDrift(), "games"); });

    [Fact]
    public void Options() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        var w = GamesOnNeonDrift(height: 1080);   // tall enough for the whole list
        Press(w, InputAction.Options);
        Shot(w, "options");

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
        var w = Open();
        var playing = w.BeginPlaying(new PlayingInfo("Neon Drift Fury", "RPCS3",
            ["PlayStation 3", "RPCS3", "Resuming where you left off", "Saves sync to your server"], "25h 50m", "Yesterday"), () => { });
        playing.Set(PlayingStage.Playing);
        Pause(1500);
        Shot(w, "playing");
        playing.Dispose();
    });

    [Fact] public void WhoIsPlaying() => Headless.Run(() => { if (OutDir is null) return; Shot(Open(askWhoIsPlaying: true), "who"); });

    [Fact]
    public void Menu() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        var w = Open();
        _ = w.ShowMainMenuAsync();
        Pause(400);
        Shot(w, "menu");
    });

    [Fact]
    public void Update() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        var w = Open();
        var info = new UpdateInfo("1.1.0", "RomM Client v1.1.0",
            "## What's new\n- Send feedback or report a problem from the menu. You see exactly what is sent first.\n- Game updates for PlayStation 3, from Sony or from your RomM server.\n" +
            "- Downloadable content for PSP games kept with the game on your server.\n- Choose who is playing when the app starts, even with one account.\n\n## Fixes\n- The Discord status names the emulator without repeating the platform.\n- Long menus scroll on short windows.",
            DateTimeOffset.UtcNow.AddHours(-3), false, "RommClient-Setup-1.1.0.exe", "https://example.org/x.exe", 16 * 1024 * 1024, null);
        _ = new UpdateFlow(Demo.Value, w, _ => Task.FromResult<UpdateInfo?>(info)).CheckAsync(askedByUser: true);
        Pause(500);
        Shot(w, "update");
    });

    private sealed class Accepting : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{Guid.NewGuid()}}"}""", Encoding.UTF8, "application/json") });
    }

    [Fact]
    public void FeedbackReview() => Headless.Run(() =>
    {
        if (OutDir is null) return;
        var svc = Demo.Value;
        svc.Reports = new ReportService(svc.Settings, svc.Activity, null, new HttpClient(new Accepting()))
        {
            ClientOverride = () => new RommClient.Contracts.ClientInfo { AppVersion = "1.0.0", Os = "Windows 11", Architecture = "X64" },   // not this computer's
        };
        var w = Open();
        _ = new ReportingFlow(svc, w).FeedbackAsync();
        Pause(300);
        Press(w, InputAction.Accept);   // 5 · Great
        TypeAndDone(w, "Love the Home page. It would be great to see my collections there too.");
        Press(w, InputAction.Accept);   // no reply wanted
        Shot(w, "feedback");
    });
}
