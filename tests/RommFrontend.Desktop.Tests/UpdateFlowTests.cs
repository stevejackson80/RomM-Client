using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

public sealed class UpdateFlowTests
{
    private static readonly UpdateInfo Newer = new("9.9.9", "RomM Client v9.9.9", "## What's new\n- A shiny thing", new DateTimeOffset(2026, 11, 13, 10, 0, 0, TimeSpan.Zero),
        true, "RommClient-Setup-9.9.9.exe", "https://example.test/x.exe", 16 * 1024 * 1024, null);

    private static MainWindow Open()
    {
        var window = new MainWindow(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

    private static void Reset() { Settings.IgnoredUpdateVersion = ""; Settings.UpdateRemindAfter = null; }

    [Fact]
    public void The_menu_has_a_check_for_updates_entry_showing_the_version() => Headless.Run(() =>
    {
        var w = Open();
        _ = w.ShowMainMenuAsync();
        Settle();
        var texts = Texts(w);
        Assert.Contains("Check for updates", texts);
        Assert.Contains("Version " + UpdateService.CurrentVersion, texts);
        Assert.Contains("Quit", texts);
    });

    [Fact]
    public void A_new_version_is_shown_with_its_details_and_the_three_choices() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        var flow = new UpdateFlow(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();

        var texts = Texts(w);
        Assert.Contains("Update available", texts);
        var message = string.Join("\n", texts);
        Assert.Contains("Version 9.9.9 is available", message);
        Assert.Contains($"you have {UpdateService.CurrentVersion}", message);
        Assert.Contains("A shiny thing", message);
        Assert.Contains("16 MB", message);
        Assert.Contains("Download and install", texts);
        Assert.Contains("Remind me later", texts);
        Assert.Contains("Ignore this version", texts);
        Reset();
    });

    [Fact]
    public void Ignoring_a_version_means_the_start_up_check_stays_quiet_about_it() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        var flow = new UpdateFlow(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Right, InputAction.Right, InputAction.Accept);   // "Ignore this version"
        Assert.Equal("9.9.9", Settings.IgnoredUpdateVersion);
        Assert.DoesNotContain("Update available", Texts(w));

        _ = flow.CheckAsync(askedByUser: false);                              // the next start-up
        Settle();
        Assert.DoesNotContain("Update available", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);                               // the menu still shows it
        Settle();
        Assert.Contains("Update available", Texts(w));
        Reset();
    });

    [Fact]
    public void Remind_me_later_waits_at_least_six_hours() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        var flow = new UpdateFlow(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        var before = DateTimeOffset.Now;
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Right, InputAction.Accept);                      // "Remind me later"

        Assert.True(Settings.UpdateRemindAfter >= before + TimeSpan.FromHours(6));
        Assert.Equal("", Settings.IgnoredUpdateVersion);
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("Update available", Texts(w));
        Reset();
    });

    [Fact]
    public void Download_and_install_starts_the_install() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        UpdateInfo? installed = null;
        var flow = new UpdateFlow(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), u => { installed = u; return Task.CompletedTask; });
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Accept);
        Assert.Equal("9.9.9", installed?.Version);
        Reset();
    });

    [Fact]
    public void Asking_when_there_is_nothing_new_says_so_but_the_start_up_check_does_not() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        var flow = new UpdateFlow(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(null));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("You're up to date", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);
        Settle();
        Assert.Contains("You're up to date", Texts(w));
    });

    [Fact]
    public void A_failed_check_is_reported_only_when_the_player_asked() => Headless.Run(() =>
    {
        Reset();
        var w = Open();
        var flow = new UpdateFlow(Fixture.Services, w, _ => throw new HttpRequestException("offline"));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("Couldn't check for updates", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);
        Settle();
        Assert.Contains("Couldn't check for updates", Texts(w));
    });
}
