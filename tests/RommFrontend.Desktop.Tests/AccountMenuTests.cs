using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for account menu.</summary>
public sealed class AccountMenuTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-account-ui-" + Guid.NewGuid().ToString("N"));

    private MainWindow? _window;

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    /// <summary>A window for an install with two accounts, alice (signed in) and bob.</summary>
    private (MainWindow Window, AppServices Services, string BobId) Open(bool ask = false, bool second = true, Func<CancellationToken, Task<RommFrontend.Core.Updates.UpdateInfo?>>? updateCheck = null, bool atStart = true)
    {
        Directory.CreateDirectory(_root);
        string file = Path.Combine(_root, "settings.json");
        AppSettings s = new() { ServerUrl = "http://127.0.0.1:9", Username = "alice", AutoSyncOnStart = false, CheckForUpdates = false, Fullscreen = false, ReportsUrl = "off" };
        s.SetSecret("pw");
        new SettingsStore(file).Save(s);

        AppServices svc = AppServices.CreateAt(_root, file, null);
        AccountEntry? bob = second ? svc.AddAccount("http://127.0.0.1:9", "bob", "pw2", isToken: false) : null;
        svc = AppServices.CreateAt(_root, file, svc.Accounts.Original!.Id);   // alice again (adding made bob the active one)
        // Adding bob wrote the shared settings with their defaults, which turn the update check back on: it would ask the real releases
        // list and, whenever a newer release is out, cover the screen with its question part-way through a test.
        svc.Settings.CheckForUpdates = updateCheck is not null;
        svc.Settings.AutoSyncOnStart = false;

        MainWindow window = _window = new MainWindow(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900, AskWhoIsPlaying = ask, CheckAppUpdateAtStart = atStart };
        if (updateCheck is not null) window.Updates = new UpdateFlow(svc, window, updateCheck);
        window.Show();
        Settle();
        return (window, svc, bob?.Id ?? "");
    }

    private static void Settle()
    {
        for (int i = 0; i < 6; i++)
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
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    /// <summary>Types into the on-screen keyboard that is open and finishes (as a physical keyboard and Done would).</summary>
    private static void TypeAndDone(MainWindow w, string text)
    {
        OnScreenKeyboard keyboard = (RommFrontend.Desktop.Views.OnScreenKeyboard)w.FindControl<Avalonia.Controls.ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    // ------------------------------------------------------------------ "Who's playing?"
    [Fact]
    public void The_update_check_runs_before_who_is_playing_is_shown() => Headless.Run(() =>
    {
        List<bool> pickerWasUp = new();
        Task<RommFrontend.Core.Updates.UpdateInfo?> Check(CancellationToken _)
        {
            pickerWasUp.Add(_window!.GetVisualDescendants().OfType<ProfilePickerView>().Any());
            return Task.FromResult<RommFrontend.Core.Updates.UpdateInfo?>(null);
        }
        (MainWindow? w, AppServices _, string _) = Open(ask: true, updateCheck: Check);
        Settle();
        Assert.Equal([false], pickerWasUp);   // asked once, and the picker was not on screen yet
        Assert.Contains("Who's playing?", Texts(w));   // and the picker follows
    });


    [Fact]
    public void The_update_check_runs_at_start_with_a_single_account_too() => Headless.Run(() =>
    {
        int calls = 0;
        Open(ask: true, second: false, updateCheck: _ => { calls++; return Task.FromResult<RommFrontend.Core.Updates.UpdateInfo?>(null); });
        Settle();
        Assert.Equal(1, calls);
    });

    [Fact]
    public void A_window_opened_by_changing_account_does_not_check_for_an_update_again() => Headless.Run(() =>
    {
        int calls = 0;
        Open(ask: false, updateCheck: _ => { calls++; return Task.FromResult<RommFrontend.Core.Updates.UpdateInfo?>(null); }, atStart: false);
        Settle();
        Assert.Equal(0, calls);
    });

    [Fact]
    public void With_two_accounts_start_up_asks_who_is_playing() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: true);
        List<string> texts = Texts(w);
        Assert.Contains("Who's playing?", texts);
        Assert.Contains("alice", texts);
        Assert.Contains("bob", texts);
        Assert.Contains("Add account", texts);
        Assert.False(w.FindControl<Avalonia.Controls.Control>("Tabs")!.IsVisible);   // the library has not opened yet
        Shot(w, "profile-picker");
    });

    [Fact]
    public void Choosing_the_account_used_last_opens_the_library() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: true);
        string? switched = null;
        w.AccountSwitchRequested += (id, _) => switched = id;

        Press(w, InputAction.Accept);   // alice is highlighted: she played last

        Assert.Null(switched);
        List<string> texts = Texts(w);
        Assert.DoesNotContain("Who's playing?", texts);
        Assert.True(w.FindControl<Avalonia.Controls.Control>("Tabs")!.IsVisible);
    });

    [Fact]
    public void Choosing_another_account_reopens_the_app_as_them() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string? bobId) = Open(ask: true);
        string? switched = null;
        w.AccountSwitchRequested += (id, _) => switched = id;

        Press(w, InputAction.Right, InputAction.Accept);

        Assert.Equal(bobId, switched);
    });

    [Fact]
    public void The_start_up_screen_can_add_an_account() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: true);
        Press(w, InputAction.Right, InputAction.Right, InputAction.Accept);   // the last tile
        Assert.Contains("Add an account", Texts(w));
    });

    [Fact]
    public void Back_on_the_start_up_screen_asks_about_quitting() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: true);
        Press(w, InputAction.Back);
        Assert.Contains("Quit RomM Frontend?", Texts(w));
    });

    [Fact]
    public void A_single_account_is_asked_too_and_the_screen_can_add_another() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: true, second: false);
        List<string> texts = Texts(w);
        Assert.Contains("Who's playing?", texts);
        Assert.Contains("alice", texts);
        Assert.Contains("Add account", texts);
        Assert.False(w.FindControl<Avalonia.Controls.Control>("Tabs")!.IsVisible);   // the library waits for a choice

        Press(w, InputAction.Accept);   // alice, the only one, is highlighted
        Assert.DoesNotContain("Who's playing?", Texts(w));
        Assert.True(w.FindControl<Avalonia.Controls.Control>("Tabs")!.IsVisible);
    });

    [Fact]
    public void A_window_not_started_normally_is_not_asked() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open(ask: false);   // for example after switching account, which must not ask again
        Assert.DoesNotContain("Who's playing?", Texts(w));
        Assert.True(w.FindControl<Avalonia.Controls.Control>("Tabs")!.IsVisible);
    });

    [Fact]
    public void The_top_bar_shows_who_is_signed_in() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open();
        Assert.Contains("alice", Texts(w));
        Shot(w, "accounts-topbar");
    });

    [Fact]
    public void The_menu_has_an_accounts_row_naming_the_account_and_server() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open();
        w.ShowTab(MainWindow.LibraryTab);
        Settle();
        List<string> texts = Texts(w);
        Assert.Contains("Accounts", texts);
        Assert.Contains("alice · 127.0.0.1:9", texts);
        Press(w, InputAction.Back);
    });

    [Fact]
    public void The_accounts_menu_lists_every_account_and_can_switch_to_another() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string? bobId) = Open();
        string? switched = null;
        w.AccountSwitchRequested += (id, _) => switched = id;

        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();
        List<string> texts = Texts(w);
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
        (MainWindow? w, AppServices? svc, string? bobId) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();

        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // starts on Cancel; Remove is one to the left
        TypeAndDone(w, "pw2");                                   // bob's own password
        Assert.Contains("Remove this account?", Texts(w));
        Press(w, InputAction.Back);                              // changed my mind: back to the list
        Assert.NotNull(svc.Accounts.Find(bobId));

        Press(w, InputAction.Accept);                            // the list is open again, on alice
        Press(w, InputAction.Back);
        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        TypeAndDone(w, "pw2");
        Press(w, InputAction.Left, InputAction.Accept);          // the question starts on Cancel; confirm
        Assert.Null(svc.Accounts.Find(bobId));
    });

    [Fact]
    public void Only_the_owner_can_remove_an_account_a_wrong_password_removes_nothing() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices? svc, string? bobId) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();

        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        Assert.Contains("bob's password, to remove the account", Texts(w));
        TypeAndDone(w, "not-bobs");
        Assert.Contains("Wrong password", Texts(w));
        Assert.DoesNotContain("Remove this account?", Texts(w));
        Assert.NotNull(svc.Accounts.Find(bobId));

        Press(w, InputAction.Accept);                            // Try again (the highlighted answer)
        TypeAndDone(w, "alices-password");                       // another account's password is no good either
        Press(w, InputAction.Accept);
        TypeAndDone(w, "pw");                                    // and neither is the signed-in user's: third and last try
        Assert.Contains("Not removed", Texts(w));
        Press(w, InputAction.Accept);                            // OK
        Assert.NotNull(svc.Accounts.Find(bobId));
        Assert.Equal(2, svc.Accounts.Accounts.Count);
    });

    [Fact]
    public void Closing_the_password_box_cancels_the_removal() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices? svc, string? bobId) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();
        Press(w, InputAction.Down, InputAction.Accept);          // bob
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        Press(w, InputAction.Back);                              // closes the keyboard with nothing typed
        Assert.DoesNotContain("Remove this account?", Texts(w));
        Assert.NotNull(svc.Accounts.Find(bobId));
    });

    [Fact]
    public void Removing_the_signed_in_account_goes_back_to_who_is_playing_when_others_remain() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices? svc, string? bobId) = Open();
        bool asked = false;
        string? switched = "not called";
        w.WhoIsPlayingRequested += () => asked = true;
        w.AccountSwitchRequested += (id, _) => switched = id;

        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();
        Press(w, InputAction.Accept);                            // alice, who is signed in
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        TypeAndDone(w, "pw");
        Press(w, InputAction.Left, InputAction.Accept);          // confirm

        Assert.True(asked);
        Assert.Equal("not called", switched);                    // not straight into someone's library
        Assert.NotNull(svc.Accounts.Find(bobId));
        Assert.Single(svc.Accounts.Accounts);
    });

    [Fact]
    public void Removing_the_only_account_goes_to_the_first_run_screen() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices? svc, string _) = Open(second: false);
        bool asked = false;
        string? switched = "not called";
        w.WhoIsPlayingRequested += () => asked = true;
        w.AccountSwitchRequested += (id, _) => switched = id;

        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();
        Press(w, InputAction.Accept);                            // alice
        Press(w, InputAction.Left, InputAction.Accept);          // Remove
        TypeAndDone(w, "pw");
        Press(w, InputAction.Left, InputAction.Accept);          // confirm

        Assert.False(asked);                                     // nobody to choose from
        Assert.Null(switched);                                   // a null account: the first-run screen
        Assert.Empty(svc.Accounts.Accounts);
    });

    [Fact]
    public void Add_account_opens_the_sign_in_screen_for_another_account() => Headless.Run(() =>
    {
        (MainWindow? w, AppServices _, string _) = Open();
        _ = new AccountsMenu(w.Services, w).ShowAsync();
        Settle();

        Press(w, InputAction.Down, InputAction.Down, InputAction.Accept);   // Add account
        Assert.Contains("Add an account", Texts(w));
    });
}
