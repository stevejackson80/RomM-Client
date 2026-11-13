using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class AccountMenuTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-account-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A window for an install with two accounts, alice (signed in) and bob.</summary>
    private (MainWindow Window, AppServices Services, string BobId) Open()
    {
        Directory.CreateDirectory(_root);
        var file = Path.Combine(_root, "settings.json");
        var s = new AppSettings { ServerUrl = "http://127.0.0.1:9", Username = "alice", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false };
        s.SetSecret("pw");
        new SettingsStore(file).Save(s);

        var svc = AppServices.CreateAt(_root, file, null);
        var bob = svc.AddAccount("http://127.0.0.1:9", "bob", "pw2", isToken: false);
        svc = AppServices.CreateAt(_root, file, svc.Accounts.Original!.Id);   // alice again (adding made bob the active one)

        var window = new MainWindow(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        Settle();
        return (window, svc, bob.Id);
    }

    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Saves a picture when ROMM_SCREENSHOT_DIR is set (for looking at the result; asserts nothing).</summary>
    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    [Fact]
    public void The_top_bar_shows_who_is_signed_in() => Headless.Run(() =>
    {
        var (w, _, _) = Open();
        Assert.Contains("alice", Texts(w));
        Shot(w, "accounts-topbar");
    });

    [Fact]
    public void The_menu_has_an_accounts_row_naming_the_account_and_server() => Headless.Run(() =>
    {
        var (w, _, _) = Open();
        _ = w.ShowMainMenuAsync();
        Settle();
        var texts = Texts(w);
        Assert.Contains("Accounts", texts);
        Assert.Contains("alice · 127.0.0.1:9", texts);
        Press(w, InputAction.Back);
    });

    [Fact]
    public void The_accounts_menu_lists_every_account_and_can_switch_to_another() => Headless.Run(() =>
    {
        var (w, _, bobId) = Open();
        string? switched = null;
        w.AccountSwitchRequested += id => switched = id;

        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();
        var texts = Texts(w);
        Assert.Contains("alice", texts);
        Assert.Contains("bob", texts);
        Assert.Contains("Add account", texts);
        Assert.Contains("127.0.0.1:9 · signed in", texts);
        Shot(w, "accounts-menu");

        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Assert.Contains("Switch to", Texts(w));
        Press(w, InputAction.Left, InputAction.Left, InputAction.Accept);   // starts on Cancel; "Switch to" is two to the left
        Assert.Equal(bobId, switched);
    });

    [Fact]
    public void An_account_can_be_removed_after_asking() => Headless.Run(() =>
    {
        var (w, svc, bobId) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();

        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // starts on Cancel; Remove is one to the left
        Assert.Contains("Remove this account?", Texts(w));
        Press(w, InputAction.Back);                              // changed my mind: back to the list
        Assert.NotNull(svc.Accounts.Find(bobId));

        Press(w, InputAction.Accept);                            // the list is open again, on alice
        Press(w, InputAction.Back);
        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        Press(w, InputAction.Left, InputAction.Accept);          // the question starts on Cancel; confirm
        Assert.Null(svc.Accounts.Find(bobId));
    });

    [Fact]
    public void Add_account_opens_the_sign_in_screen_for_another_account() => Headless.Run(() =>
    {
        var (w, _, _) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();

        Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);   // Add account
        Assert.Contains("Add an account", Texts(w));
    });
}
