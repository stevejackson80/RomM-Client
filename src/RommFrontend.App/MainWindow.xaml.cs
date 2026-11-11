using System.Windows;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using System.Windows.Controls;
using System.Windows.Input;
using RommFrontend.App.Input;
using RommFrontend.App.Services;
using RommFrontend.App.Views;
using RommFrontend.Core.Api;

namespace RommFrontend.App;

public partial class MainWindow : Window
{
    private readonly AppServices _svc;
    private readonly InputRouter _input;
    private readonly Stack<UserControl> _stack = new();
    private readonly Stack<ContentControl> _dialogs = new();

    // The main pages, in the order of the tab bar: Home, Platforms, Collections, Search. The one being shown sits at the
    // bottom of _stack; anything opened from it (a game list) is pushed on top.
    private UserControl[] _pages = [];
    private int _tab;
    private bool _barFocused;

    private const int SearchTab = 3;

    public PlayService Play { get; }

    /// <summary>Plays a game's soundtrack from the server (streamed, cached only if streaming fails).</summary>
    public SoundtrackPlayer Soundtrack { get; }

    public MainWindow(AppServices svc)
    {
        InitializeComponent();
        _svc = svc;
        Play = new PlayService(svc, this);
        Soundtrack = new SoundtrackPlayer(svc);
        Soundtrack.Changed += UpdateNowPlaying;
        _input = new InputRouter(this);
        _input.ActionRaised += OnAction;
        _input.QuitGameRequested += () => Play.StopRunningGame(); // hold Back+Start (Share+Options) to close a running game
        // Clicking the dimmed area outside the menu closes it, like any menu.
        DialogLayer.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == DialogLayer && _dialogs.Count > 0 && _dialogs.Peek() is MenuPanel m) m.Handle(InputAction.Back);
        };
        _input.ActiveDeviceChanged += d => { ShowHints(); UpdateTabs(); (ViewHost.Content as IView)?.OnDeviceChanged(d); };
        Tabs.PageClicked += i => { if (_dialogs.Count == 0 && _stack.Count <= 1) ShowTab(i); };
        Tabs.MenuClicked += () => { if (_dialogs.Count == 0) _ = ShowMainMenuAsync(); };
        PreviewMouseDown += (_, _) => _input.NotifyMouseUsed();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F11) { ApplyFullscreen(!IsFullscreen); e.Handled = true; } };
        // A physical keyboard types into the on-screen keyboard when it is open.
        PreviewTextInput += (_, e) =>
        {
            if (_dialogs.Count > 0 && _dialogs.Peek() is ITextSink sink) { sink.TypeText(e.Text); e.Handled = true; }
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Back && _dialogs.Count > 0 && _dialogs.Peek() is ITextSink sink) { sink.Backspace(); e.Handled = true; }
        };

        // Cursor is hidden for couch use but reappears on mouse movement, and hides again when idle
        // or when the keyboard/controller takes over.
        _cursorTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _cursorTimer.Tick += (_, _) => HideCursor();
        PreviewMouseMove += OnMouseMoved;
        // Right-click or the mouse "back" button acts like B/Esc (but leave text boxes' context menu alone).
        PreviewMouseUp += (_, e) =>
        {
            var back = e.ChangedButton == MouseButton.XButton1 ||
                       (e.ChangedButton == MouseButton.Right && e.OriginalSource is not System.Windows.Controls.Primitives.TextBoxBase
                        && Keyboard.FocusedElement is not System.Windows.Controls.TextBox);
            if (back && _input.Enabled) { e.Handled = true; OnAction(InputAction.Back); }
        };
        _input.ActionRaised += _ => HideCursor();
        ApplyFullscreen(svc.Settings.Fullscreen);
        Loaded += async (_, _) => await StartAsync();
    }

    private IReadOnlyList<Hint> _hints = [];

    /// <summary>Redraws the footer legend using the names/icons of the device in use.</summary>
    private void ShowHints() => HintBar.Render(_barFocused ? BarHints : _hints, _input.ActiveDevice);

    private static readonly IReadOnlyList<Hint> BarHints =
    [
        new("Change page", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Menu", Glyph.Menu),
    ];

    private readonly System.Windows.Threading.DispatcherTimer _cursorTimer;
    private Point _lastMouse;

    private bool IsFullscreen => WindowStyle == WindowStyle.None;

    private void OnMouseMoved(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if ((p - _lastMouse).Length < 3) return; // ignore jitter and the synthetic move after hiding
        _lastMouse = p;
        _input.NotifyMouseUsed();
        ForceCursor = false;
        Cursor = Cursors.Arrow;
        _cursorTimer.Stop();
        _cursorTimer.Start();
    }

    private void HideCursor()
    {
        _cursorTimer.Stop();
        if (IsFullscreen) Cursor = Cursors.None;
    }

    private void ApplyFullscreen(bool on)
    {
        // NoResize + None + Maximized covers the taskbar; fall back to a normal window when toggled off.
        WindowState = WindowState.Normal;
        WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
        if (on) WindowState = WindowState.Maximized;
        Cursor = Cursors.Arrow; // hidden after idle/keyboard/controller use, see HideCursor
        if (on) _cursorTimer?.Start();
        _svc.Settings.Fullscreen = on;
        _svc.SaveSettings();
    }

    // ---------- startup & navigation ----------

    private async Task StartAsync()
    {
        if (!_svc.Settings.IsConfigured) { Navigate(new SetupView(_svc, this)); return; }

        CreatePages();
        ShowTab(0);
        if (_svc.Settings.AutoSyncOnStart) await SyncAsync(silentOnFailure: true);
    }

    private void CreatePages()
    {
        _pages =
        [
            new HomeView(_svc, this),
            new PlatformsView(_svc, this),
            new CollectionsView(_svc, this),
            NewSearchPage(),
        ];
    }

    private GamesView NewSearchPage() => new(_svc, this, GameListSource.ForSearch(_svc.Library.Current));

    /// <summary>Switches to a main page, dropping anything opened on top of the current one.</summary>
    private void ShowTab(int index, bool keepBarFocus = false)
    {
        _tab = (index % _pages.Length + _pages.Length) % _pages.Length;
        _barFocused = keepBarFocus;
        _stack.Clear();
        _stack.Push(_pages[_tab]);
        Show(_pages[_tab]);
    }

    private bool OnMainPage => _stack.Count == 1 && Array.IndexOf(_pages, _stack.Peek()) >= 0;

    private void UpdateTabs()
    {
        Tabs.Visibility = OnMainPage ? Visibility.Visible : Visibility.Collapsed;
        Tabs.Set(_tab, _barFocused && OnMainPage, _input.ActiveDevice);
    }

    private void FocusBar(bool on)
    {
        if (_barFocused == on) return;
        _barFocused = on;
        if (on) Keyboard.Focus(this);   // a text box must not keep the keys the bar needs
        else (ViewHost.Content as IView)?.OnShown();
        UpdateTabs();
        ShowHints();
    }

    /// <summary>Handles the keys that belong to the page itself when the page did not use them.</summary>
    private void HandleMainPage(InputAction action)
    {
        switch (action)
        {
            case InputAction.PageLeft: ShowTab(_tab - 1); break;
            case InputAction.PageRight: ShowTab(_tab + 1); break;
            case InputAction.Up: FocusBar(true); break;
            case InputAction.Menu: _ = ShowMainMenuAsync(); break;
            case InputAction.Back:
                if (_tab != 0) ShowTab(0); else _ = ConfirmQuitAsync();
                break;
        }
    }

    private void HandleBar(InputAction action)
    {
        switch (action)
        {
            case InputAction.Left or InputAction.PageLeft: ShowTab(_tab - 1, keepBarFocus: true); break;
            case InputAction.Right or InputAction.PageRight: ShowTab(_tab + 1, keepBarFocus: true); break;
            case InputAction.Down or InputAction.Accept or InputAction.Back: FocusBar(false); break;
            case InputAction.Menu: _ = ShowMainMenuAsync(); break;
        }
    }

    public void Navigate(UserControl view)
    {
        _stack.Push(view);
        Show(view);
    }

    public void GoBack()
    {
        if (_stack.Count <= 1) return;
        _stack.Pop();
        Show(_stack.Peek());
    }

    private void Show(UserControl view)
    {
        ViewHost.Content = view;
        var page = Array.IndexOf(_pages, view);
        if (page >= 0) _tab = page;
        if (!OnMainPage) _barFocused = false;
        UpdateTabs();
        if (view is IView v) { _hints = v.Hints; ShowHints(); v.OnDeviceChanged(_input.ActiveDevice); v.OnShown(); }
    }

    private void OnAction(InputAction action)
    {
        if (_dialogs.Count > 0) { ((IInputHandler)_dialogs.Peek()).Handle(action); return; }
        if (OnMainPage && _barFocused) { HandleBar(action); return; }
        var handled = (ViewHost.Content as IInputHandler)?.Handle(action) ?? false;
        if (!handled && OnMainPage)
        {
            HandleMainPage(action);
            handled = action != InputAction.Soundtrack;
        }

        // The soundtrack button works on every screen: a view that doesn't use it leaves it to pause/resume.
        if (!handled && action == InputAction.Soundtrack) Soundtrack.TogglePause();
    }

    // ---------- soundtrack now-playing ----------

    private void UpdateNowPlaying()
    {
        var s = Soundtrack;
        if (!s.IsActive)
        {
            NowPlaying.Visibility = Visibility.Collapsed;
            if (s.Error != null) StatusText.Text = "Soundtrack: " + s.Error;
            return;
        }

        var name = s.Rom is null ? "" : s.Rom.Title;
        var track = s.TrackCount > 1 ? $"  ·  track {s.TrackIndex + 1}/{s.TrackCount}" : "";
        var time = s.Duration > TimeSpan.Zero ? $"  {Fmt(s.Position)} / {Fmt(s.Duration)}" : s.State == SoundtrackState.Loading ? $"  {s.Source.ToLowerInvariant()}…" : "";
        NowPlayingIcon.Text = s.State == SoundtrackState.Playing ? "" : s.State == SoundtrackState.Paused ? "" : "";
        NowPlayingText.Text = $"{name}{track}{time}";
        NowPlayingBar.Value = s.Duration > TimeSpan.Zero ? Math.Clamp(s.Position.TotalSeconds / s.Duration.TotalSeconds, 0, 1) : 0;
        NowPlayingBar.Visibility = s.Duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        NowPlaying.Visibility = Visibility.Visible;

        static string Fmt(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

    private void OnNowPlayingClick(object sender, MouseButtonEventArgs e) => Soundtrack.TogglePause();

    // ---------- dialogs ----------

    private void PushDialog(ContentControl dialog)
    {
        _dialogs.Push(dialog);
        ShowTopDialog();
    }

    private void PopDialog()
    {
        _dialogs.Pop();
        ShowTopDialog();
    }

    private void ShowTopDialog()
    {
        var top = _dialogs.Count > 0 ? _dialogs.Peek() : null;
        DialogHost.Content = top;
        DialogLayer.Visibility = top is null ? Visibility.Collapsed : Visibility.Visible;

        // The keyboard sits at the bottom with a lighter scrim so the list behind stays visible while typing.
        var keyboard = top is OnScreenKeyboard;
        var menu = top is MenuPanel; // the menu is a full-height panel docked to the right edge
        DialogHost.HorizontalAlignment = menu ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        DialogHost.VerticalAlignment = menu ? VerticalAlignment.Stretch : keyboard ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        DialogHost.Margin = keyboard ? new Thickness(0, 0, 0, 24) : new Thickness(0);
        DialogLayer.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(keyboard ? (byte)0x66 : menu ? (byte)0x99 : (byte)0xCC, 0, 0, 0));

        _input.CaptureText = top is ITextSink; // a physical keyboard then types into the on-screen keyboard
    }

    /// <summary>True when the last input came from a gamepad, so text entry should use the on-screen keyboard.</summary>
    public InputSource ActiveDevice => _input.ActiveDevice;

    public bool UsingController => _input.ActiveDevice != InputSource.KeyboardMouse;

    /// <summary>True while a menu, keyboard or message is open on top of the current screen.</summary>
    public bool HasDialogOpen => _dialogs.Count > 0;

    public async Task<KeyboardResult> ShowKeyboardAsync(KeyboardOptions options)
    {
        var osk = new OnScreenKeyboard(options, _input.ActiveDevice);
        PushDialog(osk);
        try { return await osk.Result; }
        finally { PopDialog(); }
    }

    /// <returns>Chosen option index, or -1 if dismissed with Back.</returns>
    public Task<int> ChoiceAsync(string title, string message, params string[] options) =>
        ChoiceAsync(title, message, 0, options);

    /// <param name="defaultIndex">Which option starts highlighted (use the safe choice for destructive questions).</param>
    public async Task<int> ChoiceAsync(string title, string message, int defaultIndex, string[] options)
    {
        var dlg = new ChoiceDialog(title, message, options, _input.ActiveDevice, defaultIndex);
        PushDialog(dlg);
        try { return await dlg.Result; }
        finally { PopDialog(); }
    }

    public ProgressDialog BeginProgress(string title)
    {
        ProgressDialog? dlg = null;
        dlg = new ProgressDialog(title, () => PopDialog(), _input.ActiveDevice);
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>Hide our window and stop reading the pad while an emulator owns the screen.</summary>
    public void SetGameRunning(bool running)
    {
        _input.Enabled = !running;
        if (running)
        {
            Soundtrack.Stop(); // the emulator owns the audio now
            WindowState = WindowState.Minimized;
        }
        else
        {
            WindowState = IsFullscreen || _svc.Settings.Fullscreen ? WindowState.Maximized : WindowState.Normal;
            Activate();
        }
    }

    // ---------- connect / sync / menu ----------

    public async Task ConnectAsync(string url, string user, string secret, bool isToken)
    {
        var previous = (_svc.Settings.ServerUrl, _svc.Settings.Username, _svc.Settings.ProtectedSecret, _svc.Settings.SecretIsToken);
        _svc.Settings.ServerUrl = RommApiClient.NormalizeUrl(url);
        _svc.Settings.Username = user;
        _svc.Settings.SecretIsToken = isToken;
        _svc.Settings.SetSecret(secret);
        _svc.Connect();

        using var progress = BeginProgress("Connecting");
        try
        {
            progress.Report(("Contacting " + _svc.Settings.ServerUrl, double.NaN));
            await _svc.Client!.TestConnectionAsync(progress.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            (_svc.Settings.ServerUrl, _svc.Settings.Username, _svc.Settings.ProtectedSecret, _svc.Settings.SecretIsToken) = previous;
            progress.Dispose();
            await ChoiceAsync("Connection failed", ex.Message, "OK");
            return;
        }
        catch (OperationCanceledException) { return; }

        _svc.SaveSettings();
        progress.Dispose();

        CreatePages();
        ShowTab(0);
        await SyncAsync(silentOnFailure: false);
    }

    public async Task SyncAsync(bool silentOnFailure)
    {
        if (_svc.Client is null) return;
        using var progress = BeginProgress("Syncing library");
        try
        {
            var status = new Progress<string>(s => progress.Report((s, double.NaN)));
            await _svc.RefreshUserNameAsync(_svc.Client);
            await _svc.EnsureDeviceAsync(_svc.Client);
            await _svc.Stats.FlushAsync(_svc.Client, progress.Token); // send any play sessions saved while offline first
            await _svc.Library.SyncAsync(_svc.Client, status, progress.Token);
            try { await _svc.Saves.PushPendingAsync(progress.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { /* saves are retried next time */ }
            StatusText.Text = $"Synced {_svc.Library.Current!.Roms.Count} games";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StatusText.Text = "Offline – showing cached library";
            if (!silentOnFailure)
            {
                progress.Dispose();
                await ChoiceAsync("Sync failed", ex.Message, "OK");
            }
        }
        finally { ReloadPages(); }
    }

    /// <summary>Redraws every main page from the freshly synced library.</summary>
    private void ReloadPages()
    {
        if (_pages.Length == 0) return;
        foreach (var page in _pages) (page as IReloadable)?.Reload();

        // The Search page lists every game, so it is simply rebuilt (and swapped in if it is the page underneath).
        var old = _pages[SearchTab];
        var fresh = NewSearchPage();
        _pages[SearchTab] = fresh;
        if (_stack.Count > 0 && _stack.Last() == old)
        {
            var items = _stack.Reverse().ToList();   // bottom first
            items[0] = fresh;
            _stack.Clear();
            foreach (var item in items) _stack.Push(item);
            if (_stack.Count == 1) Show(fresh);
        }
    }

    private bool _menuOpen;

    /// <summary>The main menu: a vertical panel of actions. Quitting asks its own short confirmation.</summary>
    public async Task ShowMainMenuAsync()
    {
        if (_menuOpen) return;
        _menuOpen = true;
        try
        {
            var snap = _svc.Library.Current;
            var server = Uri.TryCreate(_svc.Settings.ServerUrl, UriKind.Absolute, out var u) ? u.Host : _svc.Settings.ServerUrl;
            var items = new List<MenuEntry>
            {
                new("", "Sync library", snap is null ? "Not synced yet" : $"Last: {snap.SyncedAt.LocalDateTime:d MMM HH:mm}"),
                new("", "Server settings", server),
                new("", "Fullscreen", IsFullscreen ? "On" : "Off"),
                new("", "Autoplay soundtracks", _svc.Settings.AutoplaySoundtrack ? "On" : "Off"),
                new("", "Quit", null, Danger: true),
            };
            var size = _svc.Cache.GetCacheSizeBytes() / 1048576.0;
            var pick = await ShowMenuAsync("Menu", items, $"Downloaded games and BIOS: {size:0.#} MB");

            switch (pick)
            {
                case 0: await SyncAsync(silentOnFailure: false); break;
                case 1: Navigate(new SetupView(_svc, this)); break;
                case 2: ApplyFullscreen(!IsFullscreen); break;
                case 3:
                    _svc.Settings.AutoplaySoundtrack = !_svc.Settings.AutoplaySoundtrack;
                    _svc.SaveSettings();
                    break;
                case 4: await ConfirmQuitAsync(); break;
            }
        }
        finally { _menuOpen = false; }
    }

    /// <summary>Shows a vertical menu panel and returns the chosen index (-1 if closed).</summary>
    public async Task<int> ShowMenuAsync(string title, IReadOnlyList<MenuEntry> items, string? footer)
    {
        var panel = new MenuPanel(title, items, footer, _input.ActiveDevice);
        PushDialog(panel);
        try { return await panel.Result; }
        finally { PopDialog(); }
    }

    /// <summary>Asks one question only: quit or stay. Starts on "Stay" so a stray press can't exit.</summary>
    public async Task ConfirmQuitAsync()
    {
        var pick = await ChoiceAsync("Quit RomM Frontend?", "Your library and downloaded games are kept for next time.", 1, ["Quit", "Stay"]);
        if (pick == 0) Application.Current.Shutdown();
    }

    protected override void OnClosed(EventArgs e)
    {
        _input.Dispose();
        Soundtrack.Dispose();
        _svc.Client?.Dispose();
        base.OnClosed(e);
    }
}
