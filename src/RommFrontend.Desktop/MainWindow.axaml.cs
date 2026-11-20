using RommFrontend.Core.Controllers;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop;

public partial class MainWindow : Window
{
    private readonly AppServices _svc;
    private readonly Stack<Control> _stack = new();
    private readonly Stack<ContentControl> _dialogs = new();
    private readonly Action _profileChanged;

    // The main pages, in the order of the tab bar: Home, Platforms, Collections, Search. The one being shown sits at the
    // bottom of _stack; anything opened from it (a game list) is pushed on top.
    private Control[] _pages = [];
    private int _tab;
    private bool _barFocused;
    private InputSource _device = InputSource.KeyboardMouse;
    private GamepadInput? _pads;

    /// <summary>The controller in use, so an emulator can be told which one to read.</summary>
    internal RommFrontend.Core.Emulators.GamepadInfo? CurrentGamepad => _pads?.Primary;

    /// <summary>Plays a game's soundtrack; one for the whole app, shown in the footer while it plays.</summary>
    internal SoundtrackPlayer Soundtrack { get; }

    /// <summary>Starts games in their emulators.</summary>
    internal PlayService Play { get; }
    internal UpdateFlow Updates { get; set; }
    internal EmulatorUpdateFlow EmulatorUpdates { get; }
    private Point? _lastPointer;
    private IReadOnlyList<Hint> _hints = [];

    private const int SearchTab = 3;

    private static readonly IReadOnlyList<Hint> BarHints =
    [
        new("Change page", Glyph.Move),
        new("Open", Glyph.Confirm),
        new("Menu", Glyph.Menu),
    ];

    /// <summary>For the designer and tests that build their own window.</summary>
    public MainWindow() : this(AppServices.Create()) { }

    public MainWindow(AppServices svc) : this(svc, new SoundtrackPlayer(svc)) { }

    internal MainWindow(AppServices svc, SoundtrackPlayer soundtrack)
    {
        InitializeComponent();
        _svc = svc;
        Soundtrack = soundtrack;
        Play = new PlayService(svc, this);
        Updates = new UpdateFlow(svc, this);
        EmulatorUpdates = new EmulatorUpdateFlow(svc, this);
        Soundtrack.Changed += UpdateNowPlaying;
        NowPlaying.PointerReleased += (_, _) => Soundtrack.TogglePause();
        Tabs.PageClicked += i => { if (_dialogs.Count == 0 && _stack.Count <= 1) ShowTab(i); };
        Tabs.MenuClicked += () => { if (_dialogs.Count == 0) _ = ShowMainMenuAsync(); };
        Tabs.SyncClicked += () => _ = StopSyncAsync();
        Tabs.AccountClicked +=() => { if (_dialogs.Count == 0 && _stack.Count <= 1) _ = new AccountsMenu(_svc, this).ShowAsync(); };
        _profileChanged = () => Avalonia.Threading.Dispatcher.UIThread.Post(UpdateAccountChip);
        svc.ProfileChanged += _profileChanged;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => SetDevice(InputSource.KeyboardMouse), RoutingStrategies.Tunnel);
        UiCursor.SetPadInUse(false);   // a new window starts with the mouse
        UiCursor.Follow(this);
        // Moving the mouse brings the pointer back; a nudge of a pixel or two (a hand resting on it) does not.
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            var at = e.GetPosition(this);
            if (_lastPointer is { } last && Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y) < 3) return;
            _lastPointer = at;
            SetDevice(InputSource.KeyboardMouse);
        }, RoutingStrategies.Tunnel);
        DialogLayer.PointerPressed += (_, e) =>
        {
            if (e.Source == DialogLayer && _dialogs.Count > 0 && _dialogs.Peek() is MenuPanel m) m.Handle(InputAction.Back);
        };
        if (svc.Settings.Fullscreen) WindowState = WindowState.FullScreen;
        Opened += async (_, _) => await StartAsync();
    }

    public AppServices Services => _svc;

    /// <summary>Asks the app to reopen as another account (null: whichever is left, or the first-run screen).</summary>
    internal event Action<string?>? AccountSwitchRequested;

    internal void SwitchAccount(string? accountId) => AccountSwitchRequested?.Invoke(accountId);

    /// <summary>Asks the app to start over at "Who's playing?" (the account that was signed in has just been removed).</summary>
    internal event Action? WhoIsPlayingRequested;

    internal void AskWhoIsPlayingAgain() => WhoIsPlayingRequested?.Invoke();

    /// <summary>Shows the signed-in account (picture and name) in the top bar.</summary>
    internal void UpdateAccountChip()
    {
        if (_svc.ActiveAccount is not { } a) { Tabs.SetAccount("", null); return; }
        var picture = a.HasAvatar ? AccountsMenu.PictureFor(_svc, a) : null;
        Tabs.SetAccount(a.Label, picture);
    }

    /// <summary>The device the player last used; changes the button names and pictures shown.</summary>
    public InputSource ActiveDevice => _device;

    public bool UsingController => _device != InputSource.KeyboardMouse;

    /// <summary>True while a menu or message is open on top of the current screen.</summary>
    public bool HasDialogOpen => _dialogs.Count > 0;

    public string StatusMessage { get => StatusText.Text ?? ""; set => StatusText.Text = value; }

    // ---------- input ----------

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; return; }
        SetDevice(InputSource.KeyboardMouse);

        var inText = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
        // While the on-screen keyboard is open, a physical keyboard types into it.
        var sink = _dialogs.Count > 0 ? _dialogs.Peek() as ITextSink : null;
        if (sink != null && e.Key == Key.Back) { sink.Backspace(); e.Handled = true; return; }
        if (KeyMap.Map(e, inText, inText || sink != null) is { } action)
        {
            e.Handled = true;
            OnAction(action);
        }
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (_dialogs.Count > 0 && _dialogs.Peek() is ITextSink sink && !string.IsNullOrEmpty(e.Text))
        {
            sink.TypeText(e.Text);
            e.Handled = true;
        }
    }

    /// <summary>Starts reading game controllers. Without the SDL library the app still works with keyboard and mouse.</summary>
    internal void StartControllers()
    {
        var pads = new GamepadInput(() => IsActive);
        if (!pads.Start()) { pads.Dispose(); return; }
        _pads = pads;
        pads.StyleChoiceOf = key => _svc.Settings.ControllerStyle(key);
        pads.ActionRaised += OnAction;
        pads.QuitGameRequested += () => Play.StopRunningGame();   // hold Back + Start (Share + Options) to close a running game
        pads.DeviceUsed += SetDevice;
        // Before any input, show the button names of a pad that is already connected.
        if (pads.Connected is { } connected) SetDevice(connected);
    }

    // Right-click or the mouse "back" button acts like Esc (but leave text boxes alone).
    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var button = e.InitialPressMouseButton;
        var inText = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
        if (button == MouseButton.XButton1 || (button == MouseButton.Right && !inText))
        {
            e.Handled = true;
            OnAction(InputAction.Back);
        }
    }

    internal void SetDevice(InputSource device)
    {
        if (_device == device) return;
        _device = device;
        UiCursor.SetPadInUse(device != InputSource.KeyboardMouse);   // no pointer while a controller is in use
        ShowHints();
        UpdateTabs();
        (ViewHost.Content as IView)?.OnDeviceChanged(device);
    }

    /// <summary>Feeds an action in as if it came from the keyboard or a controller (used by controller input and tests).</summary>
    public void OnAction(InputAction action)
    {
        if (_dialogs.Count > 0) { ((IInputHandler)_dialogs.Peek()).Handle(action); return; }
        if (OnMainPage && _barFocused) { HandleBar(action); return; }
        var handled = (ViewHost.Content as IInputHandler)?.Handle(action) ?? false;
        if (!handled && OnMainPage) HandleMainPage(action);

        // The soundtrack button works on every screen: a view that doesn't use it leaves it to pause/resume.
        if (!handled && action == InputAction.Soundtrack) Soundtrack.TogglePause();
    }

    private void ToggleFullscreen()
    {
        var on = WindowState != WindowState.FullScreen;
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        _svc.Settings.Fullscreen = on;
        _svc.SaveSettings();
    }

    // ---------- startup & navigation ----------

    /// <summary>Ask "Who's playing?" before opening the library whenever an account is saved, even if there is only one (set for a normal start-up).</summary>
    internal bool AskWhoIsPlaying { get; init; }

    private async Task StartAsync()
    {
        if (_svc.Settings.IsConfigured && AskWhoIsPlaying && _svc.Accounts.Accounts.Count >= 1)
        {
            Navigate(new ProfilePickerView(_svc, this, account => _ = ProfilePickedAsync(account), () => Navigate(new SetupView(_svc, this, addAccount: true))));
            return;   // the library starts once someone is chosen
        }
        await StartCoreAsync();
        // In the background, once the library is up: a newer version is offered only if the player hasn't ignored it or asked to wait.
        if (_svc.Settings.CheckForUpdates) _ = StartupChecksAsync();
    }

    /// <summary>Someone was chosen on the start-up screen: carry on as them (reopening as another account if it is not the last one used).</summary>
    private async Task ProfilePickedAsync(Core.Storage.AccountEntry account)
    {
        if (account.Id != _svc.ActiveAccount?.Id) { SwitchAccount(account.Id); return; }
        await StartCoreAsync();
        if (_svc.Settings.CheckForUpdates) _ = StartupChecksAsync();
    }

    private async Task StartCoreAsync()
    {
        if (!_svc.Settings.IsConfigured) { Navigate(new SetupView(_svc, this)); return; }

        CreatePages();
        ShowTab(0);
        UpdateAccountChip();
        _ = RefreshProfileAsync();
        if (_svc.Settings.AutoSyncOnStart) await SyncAsync(silentOnFailure: true);
    }

    /// <summary>Reads the account's name and picture from the server in the background (the library does not wait for it).</summary>
    private async Task RefreshProfileAsync()
    {
        try { if (_svc.Client is { } client) await _svc.RefreshProfileAsync(client); }
        catch (Exception) { /* the account shows its letter until the server answers */ }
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

    /// <summary>Shows the main pages without syncing (tests and screenshots).</summary>
    internal void ShowMainPages(int tab = 0)
    {
        CreatePages();
        ShowTab(tab);
    }

    public void Navigate(Control view)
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

    private void Show(Control view)
    {
        ViewHost.Content = view;
        var page = Array.IndexOf(_pages, view);
        if (page >= 0) _tab = page;
        if (!OnMainPage) _barFocused = false;
        UpdateTabs();
        if (view is IView v) { _hints = v.Hints; ShowHints(); v.OnDeviceChanged(_device); v.OnShown(); }
    }

    /// <summary>Switches to a main page, dropping anything opened on top of the current one.</summary>
    internal void ShowTab(int index, bool keepBarFocus = false)
    {
        _tab = (index % _pages.Length + _pages.Length) % _pages.Length;
        _barFocused = keepBarFocus;
        _stack.Clear();
        _stack.Push(_pages[_tab]);
        Show(_pages[_tab]);
    }

    private bool OnMainPage => _stack.Count == 1 && Array.IndexOf(_pages, _stack.Peek()) >= 0;

    private void ShowHints() => HintBar.Render(_barFocused ? BarHints : _hints, _device);

    private void UpdateTabs()
    {
        Tabs.IsVisible = OnMainPage;
        Tabs.Set(_tab, _barFocused && OnMainPage, _device);
    }

    private void FocusBar(bool on)
    {
        if (_barFocused == on) return;
        _barFocused = on;
        if (on) Focus();   // a text box must not keep the keys the bar needs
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

    // ---------- soundtrack now-playing ----------

    private void UpdateNowPlaying()
    {
        var s = Soundtrack;
        if (!s.IsActive)
        {
            NowPlaying.IsVisible = false;
            if (s.Error != null) StatusText.Text = "Soundtrack: " + s.Error;
            return;
        }

        var name = s.Rom is null ? "" : s.Rom.Title;
        var track = s.TrackCount > 1 ? $"  ·  track {s.TrackIndex + 1}/{s.TrackCount}" : "";
        var time = s.Duration > TimeSpan.Zero ? $"  {Clock(s.Position)} / {Clock(s.Duration)}" : s.State == SoundtrackState.Loading ? $"  {s.Source.ToLowerInvariant()}…" : "";
        NowPlayingIcon.Content = Icons.Make(s.State == SoundtrackState.Paused ? "pause" : s.State == SoundtrackState.Playing ? "volume" : "music", 18, Palette.Accent, 1.8);
        NowPlayingText.Text = $"{name}{track}{time}";
        NowPlayingBar.Value = s.Duration > TimeSpan.Zero ? Math.Clamp(s.Position.TotalSeconds / s.Duration.TotalSeconds, 0, 1) : 0;
        NowPlayingBar.IsVisible = s.Duration > TimeSpan.Zero;
        NowPlaying.IsVisible = true;

        static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
    }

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
        DialogLayer.IsVisible = top is not null;

        var menu = top is MenuPanel;   // the menu is a full-height panel docked to the right edge
        var keyboard = top is OnScreenKeyboard;   // the keyboard sits at the bottom with a lighter scrim so the list behind stays visible
        var playing = top is PlayingDialog;       // the "Playing" screen fills the window
        DialogHost.HorizontalAlignment = menu ? HorizontalAlignment.Right : playing ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        DialogHost.VerticalAlignment = menu || playing ? VerticalAlignment.Stretch : keyboard ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        DialogHost.Margin = keyboard ? new Thickness(0, 0, 0, 24) : new Thickness(0);
        DialogLayer.Background = new SolidColorBrush(Color.FromArgb(keyboard ? (byte)0x66 : menu ? (byte)0x99 : (byte)0xCC, 0, 0, 0));
    }

    /// <returns>Chosen option index, or -1 if dismissed with Back.</returns>
    public Task<int> ChoiceAsync(string title, string message, params string[] options) =>
        ChoiceAsync(title, message, 0, options);

    /// <param name="defaultIndex">Which option starts highlighted (use the safe choice for destructive questions).</param>
    public async Task<int> ChoiceAsync(string title, string message, int defaultIndex, string[] options)
    {
        var dlg = new ChoiceDialog(title, message, options, _device, defaultIndex);
        PushDialog(dlg);
        try { return await dlg.Result; }
        finally { PopDialog(); }
    }

    /// <summary>Shows the "Playing" dialog for a game that is starting; dispose it when the game has closed.</summary>
    public PlayingDialog BeginPlaying(PlayingInfo info, Action stop)
    {
        var dlg = new PlayingDialog(info, stop, PopDialog, _device);
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>A question with notes that can be scrolled (see <see cref="NotesChoiceDialog"/>). Returns the chosen index, or -1.</summary>
    public async Task<int> ShowNotesChoiceAsync(string title, string header, IReadOnlyList<RommFrontend.Core.Updates.NoteBlock> notes, string[] options)
    {
        var dlg = new NotesChoiceDialog(title, header, notes, options, _device, Bounds.Height - 430);   // leaves room for the title, header and buttons
        PushDialog(dlg);
        try { return await dlg.Result; }
        finally { PopDialog(); }
    }

    /// <summary>
    /// A failure: its message, and (when reporting is set up) a "Send error report" button that shows what would be sent first.
    /// Closing the dialog sends nothing.
    /// </summary>
    public async Task ShowProblemAsync(string title, string message) => await ShowProblemAsync(title, message, null);

    internal async Task ShowProblemAsync(string title, string message, ProblemInfo? info)
    {
        _svc.Activity.Add($"{title}: {message}");
        if (!_svc.Reports.IsAvailable) { await ChoiceAsync(title, message, "OK"); return; }
        var pick = await ChoiceAsync(title, message, 0, ["OK", "Send error report"]);
        if (pick == 1) await new ReportingFlow(_svc, this).ErrorAsync(title, message, info);
    }

    public ProgressDialog BeginProgress(string title)
    {
        var dlg = new ProgressDialog(title, PopDialog, _device);
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>Shows the on-screen keyboard; completes with the text and, if one was picked, the suggestion.</summary>
    public async Task<KeyboardResult> ShowKeyboardAsync(KeyboardOptions options)
    {
        var keyboard = new OnScreenKeyboard(options, _device);
        PushDialog(keyboard);
        try { return await keyboard.Result; }
        finally { PopDialog(); }
    }

    /// <summary>The controller screen for a platform: how the pad in use (or another) maps onto the platform's controller.</summary>
    /// <summary>The controllers the controller test can look at (none when controller support could not be started).</summary>
    internal IJoystickSource Joysticks => (IJoystickSource?)_pads ?? new NoJoysticks();

    /// <summary>
    /// Shows the controller test for one device and returns what it saw when the player finishes. While it is open the controller's
    /// presses are not commands, so every button can be tested.
    /// </summary>
    internal async Task<ControllerCapture?> ShowControllerTestAsync(IJoystickSource source, JoystickEntry entry)
    {
        var reader = source.Open(entry);
        if (reader is null)
        {
            await ChoiceAsync("Couldn't open the controller", "The system would not let this app read it. Another program may be using it exclusively.", "OK");
            return null;
        }
        var dialog = new ControllerTestDialog(reader, entry.Title, _device);
        source.NavigationEnabled = false;
        PushDialog(dialog);
        try { return await dialog.Result; }
        finally
        {
            PopDialog();
            source.NavigationEnabled = true;
            reader.Dispose();
        }
    }

    public async Task ShowControllerConfigAsync(string platformSlug, string platformTitle, string? emulatorName = null, bool emulatorUses = true)
    {
        var dialog = new ControllerConfigDialog(_svc, platformSlug, platformTitle, (IPadProbe?)_pads ?? new NoPads(), _device, emulatorName, emulatorUses);
        PushDialog(dialog);
        try { await dialog.Result; }
        finally { PopDialog(); }
    }

    /// <summary>The pad in use, for the value beside a platform's "Controller" row.</summary>
    internal RommFrontend.Core.Emulators.GamepadInfo? ActivePad => _pads?.Primary;

    /// <summary>Shows a vertical menu panel and returns the chosen index (-1 if closed).</summary>
    public async Task<int> ShowMenuAsync(string title, IReadOnlyList<MenuEntry> items, string? footer)
    {
        var panel = new MenuPanel(title, items, footer, _device);
        PushDialog(panel);
        try { return await panel.Result; }
        finally { PopDialog(); }
    }

    // ---------- playing ----------

    /// <summary>Starts a game in its emulator (installing it, fetching BIOS and the game, and syncing saves first).</summary>
    public Task PlayAsync(RommRom rom) => Play.PlayAsync(rom);

    /// <summary>
    /// While an emulator owns the screen, this window stays where it is (under the "Playing" dialog) and stops listening to
    /// the controller, except for the quit chord, so the game gets every button.
    /// </summary>
    public void SetGameRunning(bool running)
    {
        GameRunning = running;
        if (_pads is { } pads) pads.Enabled = !running;
        if (running) Soundtrack.Stop();   // the emulator owns the audio now
        else Activate();                  // take the focus back from the emulator that has just closed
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
            await ShowProblemAsync("Connection failed", ex.Message);
            return;
        }
        catch (OperationCanceledException) { return; }

        _svc.RegisterSignIn();   // the first sign-in becomes the first account
        _svc.SaveSettings();
        progress.Dispose();

        CreatePages();
        ShowTab(0);
        UpdateAccountChip();
        _ = RefreshProfileAsync();
        await SyncAsync(silentOnFailure: false);
    }

    /// <summary>Checks the details work, saves them as another account and reopens the app as it.</summary>
    public async Task AddAccountAsync(string url, string user, string secret, bool isToken)
    {
        using var progress = BeginProgress("Connecting");
        try
        {
            progress.Report(("Contacting " + RommApiClient.NormalizeUrl(url), double.NaN));
            using var probe = new RommApiClient(url, user, secret, isToken);
            await probe.TestConnectionAsync(progress.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            progress.Dispose();
            await ShowProblemAsync("Connection failed", ex.Message);
            return;
        }
        catch (OperationCanceledException) { return; }

        var entry = _svc.AddAccount(url, user, secret, isToken);
        progress.Dispose();
        SwitchAccount(entry.Id);
    }

    private Task? _syncTask;
    private CancellationTokenSource? _syncCts;

    /// <summary>True while the library is syncing in the background (a turning icon and "Syncing" show in the top bar).</summary>
    public bool IsSyncing => _syncing;

    private bool _syncing;

    /// <summary>
    /// Syncs the library with the server. It runs in the background: a turning icon and the word "Syncing" show beside the account at
    /// the top, and nothing covers the screen, so the app can be used meanwhile. Asking again while it is running joins the sync that is
    /// already going. A failure the player asked for (not the one at start-up) is still reported in a message.
    /// </summary>
    public Task SyncAsync(bool silentOnFailure)
    {
        if (_svc.Client is null) return Task.CompletedTask;
        return _syncing && _syncTask is not null ? _syncTask : _syncTask = RunSyncAsync(silentOnFailure);
    }

    /// <summary>Stops the sync (or the look for emulator updates) that is running, if there is one (its icon is clicked, after asking).</summary>
    internal async Task StopSyncAsync()
    {
        if (_dialogs.Count > 0) return;
        if (IsSyncing)
        {
            var pick = await ChoiceAsync("Stop syncing?", "The library stays as it was until a sync finishes.", 0, ["Keep syncing", "Stop"]);
            if (pick == 1) _syncCts?.Cancel();
        }
        else if (_checkingEmulators)
        {
            var pick = await ChoiceAsync("Stop looking for emulator updates?", "Nothing is changed. You can look again from the menu.", 0, ["Keep looking", "Stop"]);
            if (pick == 1) _emulatorCheckCts?.Cancel();
        }
    }

    private bool _checkingEmulators;
    private CancellationTokenSource? _emulatorCheckCts;

    /// <summary>
    /// The turning sign beside the account: "Syncing" while the library syncs, else "Checking emulators" while the emulators are being looked
    /// at for updates (the same icon, so the top bar keeps one sign for background work).
    /// </summary>
    private void RefreshSign(bool? syncing = null)
    {
        var sync = syncing ?? _syncing;
        Tabs.SetSyncing(sync || _checkingEmulators, null, sync ? "Syncing" : "Checking emulators");
    }

    /// <summary>Shows the "Checking emulators" sign and gives the token that stops the check; null if one is already running.</summary>
    internal CancellationTokenSource? BeginEmulatorCheck()
    {
        if (_checkingEmulators) return null;
        _checkingEmulators = true;
        _emulatorCheckCts = new CancellationTokenSource();
        RefreshSign();
        return _emulatorCheckCts;
    }

    internal void EndEmulatorCheck()
    {
        _checkingEmulators = false;
        _emulatorCheckCts?.Dispose();
        _emulatorCheckCts = null;
        RefreshSign();
    }

    /// <summary>True while an emulator is running a game: its files are in use, so it cannot be updated.</summary>
    internal bool GameRunning { get; private set; }

    /// <summary>After start-up, one after the other so two questions never meet: the app's own update, then the emulators'.</summary>
    private async Task StartupChecksAsync()
    {
        await Updates.CheckAsync(askedByUser: false);
        await EmulatorUpdates.BackgroundAsync();
    }

    /// <summary>The emulator updates screen (see <see cref="EmulatorUpdatesDialog"/>); dispose it to close it.</summary>
    internal EmulatorUpdatesDialog BeginEmulatorUpdates(IReadOnlyList<RommFrontend.Core.Emulators.EmulatorUpdate> updates)
    {
        var dialog = new EmulatorUpdatesDialog(updates, PopDialog, _device);
        PushDialog(dialog);
        return dialog;
    }

    /// <summary>
    /// What the sync is doing now. Progress reports are delivered to the screen a moment after they are made, so the last one often
    /// arrives after the sync has finished: it is dropped then (and never brings the "Syncing" sign back).
    /// </summary>
    internal void OnSyncStatus(string stage)
    {
        if (_syncing) Tabs.SetSyncStage(stage);
    }

    private async Task RunSyncAsync(bool silentOnFailure)
    {
        using var cts = _syncCts = new CancellationTokenSource();
        var ct = cts.Token;
        _syncing = true;
        RefreshSign();
        if (_svc.Library.Current?.Roms.Count is null or 0) ReloadPages();   // an empty library says it is syncing rather than asking for a sync
        try
        {
            var status = new Progress<string>(OnSyncStatus);
            await _svc.RefreshUserNameAsync(_svc.Client!).WaitAsync(ct);   // (these two take no token, so stopping stops waiting for them)
            await _svc.RefreshProfileAsync(_svc.Client!, ct);
            await _svc.EnsureDeviceAsync(_svc.Client!).WaitAsync(ct);
            await _svc.Stats.FlushAsync(_svc.Client!, ct);   // send any play sessions saved while offline first
            await _svc.Library.SyncAsync(_svc.Client!, status, ct);
            _svc.Cache.RemoveGamesNotIn(_svc.Library.Current!.AllRoms.Select(r => r.Id).ToList());   // games deleted from the server
            try { await _svc.Saves.PushPendingAsync(ct); } catch (Exception ex) when (ex is not OperationCanceledException) { /* saves are retried next time */ }
            StatusText.Text = $"Synced {_svc.Library.Current!.Roms.Count} games" + (_svc.Library.Current.CollectionsProblem is null ? "" : " · couldn't read the collections");
            _svc.Activity.Add($"Synced the library: {_svc.Library.Current.Roms.Count} games");
        }
        catch (OperationCanceledException) { _svc.Activity.Add("Stopped syncing the library"); }
        catch (Exception ex)
        {
            StatusText.Text = "Offline – showing cached library";
            RefreshSign(syncing: false);
            if (!silentOnFailure) await ShowProblemAsync("Sync failed", ex.Message);
        }
        finally
        {
            _syncCts = null;
            _syncing = false;
            RefreshSign();
            ReloadPages();
        }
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
                new("sync", "Sync library", snap is null ? "Not synced yet" : $"Last: {snap.SyncedAt.LocalDateTime:d MMM HH:mm}"),
                new("user", "Accounts", _svc.ActiveAccount is { } who ? $"{who.Label} · {who.Host}" : server),
                new("server", "Server settings", server),
                new("fullscreen", "Fullscreen", WindowState == WindowState.FullScreen ? "On" : "Off"),
                new("music", "Autoplay soundtracks", _svc.Settings.AutoplaySoundtrack ? "On" : "Off"),
                new("user", "Discord status", !_svc.Presence.IsAvailable ? "Not set up" : _svc.Settings.DiscordPresence ? "On" : "Off"),
                new("download", "Check for updates", "Version " + Core.Updates.UpdateService.CurrentVersion),
                new("download", "Check for emulator updates", "Newer emulators and cores"),
            };
            // Only when the app knows where to send them: nothing is sent unless the player asks, and they review it first.
            var controllerRow = items.Count;
            items.Add(new("platforms", "Controller test", "Check a controller, report a problem"));
            var feedbackRow = -1;
            var problemRow = -1;
            if (_svc.Reports.IsAvailable)
            {
                feedbackRow = items.Count;
                items.Add(new("status", "Send feedback", "Tell us what you think"));
                problemRow = items.Count;
                items.Add(new("flag", "Report a problem", "You see what is sent first"));
            }
            var quitRow = items.Count;
            items.Add(new("power", "Quit", null, Danger: true));
            var pick = await ShowMenuAsync("Menu", items, null);

            switch (pick)
            {
                case 0: await SyncAsync(silentOnFailure: false); break;
                case 1: await new AccountsMenu(_svc, this).ShowAsync(); break;
                case 2: Navigate(new SetupView(_svc, this)); break;
                case 3: ToggleFullscreen(); break;
                case 4:
                    _svc.Settings.AutoplaySoundtrack = !_svc.Settings.AutoplaySoundtrack;
                    _svc.SaveSettings();
                    break;
                case 5: await ToggleDiscordAsync(); break;
                case 6: await Updates.CheckAsync(askedByUser: true); break;
                case 7: await EmulatorUpdates.CheckAllAsync(); break;
                case >= 0:   // (-1 is Back: nothing to do; the rows that may be missing are -1 too, so they are checked for)
                    if (pick == controllerRow) await new ControllerTestFlow(_svc, this, Joysticks).RunAsync();
                    else if (feedbackRow >= 0 && pick == feedbackRow) await new ReportingFlow(_svc, this).FeedbackAsync();
                    else if (problemRow >= 0 && pick == problemRow) await new ReportingFlow(_svc, this).ProblemAsync();
                    else if (pick == quitRow) await ConfirmQuitAsync();
                    break;
            }
        }
        finally { _menuOpen = false; }
    }

    /// <summary>Turns the Discord status ("Playing <game> on <emulator>") on or off for this account.</summary>
    private async Task ToggleDiscordAsync()
    {
        if (!_svc.Presence.IsAvailable)
        {
            await ChoiceAsync("Discord status isn't set up",
                "This copy of the app doesn't know which Discord application to show your game under. Put a Discord application id in settings.json as \"DiscordApplicationId\" to use it.", "OK");
            return;
        }
        _svc.Settings.DiscordPresence = !_svc.Settings.DiscordPresence;
        _svc.SaveSettings();
        _svc.Presence.SettingChanged();
        if (_svc.Settings.DiscordPresence)
            await ChoiceAsync("Discord status is on",
                "While you play, your Discord profile shows the game and the emulator, and how long you have been playing. The Discord app needs to be running on this computer. It is shown for this account only.", "OK");
    }

    /// <summary>Asks one question only: quit or stay. Starts on "Stay" so a stray press can't exit.</summary>
    public async Task ConfirmQuitAsync()
    {
        var pick = await ChoiceAsync("Quit RomM Frontend?", "Your library and downloaded games are kept for next time.", 1, ["Quit", "Stay"]);
        if (pick == 0) Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _svc.ProfileChanged -= _profileChanged;
        try { _syncCts?.Cancel(); } catch (ObjectDisposedException) { }   // a sync still running has nothing to report to
        _svc.Presence.Dispose();   // takes the status off Discord
        Soundtrack.Dispose();      // before the controllers let go of SDL: sound streams must not outlive it
        _pads?.Dispose();
        _svc.Client?.Dispose();
        base.OnClosed(e);
    }
}
