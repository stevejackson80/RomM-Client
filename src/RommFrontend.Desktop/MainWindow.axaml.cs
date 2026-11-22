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
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;
using Avalonia.Platform;
using RommFrontend.Core.Storage;

namespace RommFrontend.Desktop;

/// <summary>The app's window: holds the stack of screens and dialogs and passes input to the one on top.</summary>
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
            Point at = e.GetPosition(this);
            if (_lastPointer is { } last && Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y) < 3) return;
            _lastPointer = at;
            SetDevice(InputSource.KeyboardMouse);
        }, RoutingStrategies.Tunnel);
        DialogLayer.PointerPressed += (_, e) =>
        {
            if (e.Source == DialogLayer && _dialogs.Count > 0 && _dialogs.Peek() is MenuPanel m) m.Handle(InputAction.Back);
        };
        if (svc.Settings.Fullscreen) WindowState = WindowState.FullScreen;
        else
        {
            if (svc.Settings.WindowWidth >= MinWidth && svc.Settings.WindowHeight >= MinHeight) { Width = svc.Settings.WindowWidth; Height = svc.Settings.WindowHeight; }
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        Resized += (_, _) => RememberWindowSize();
        Opened += async (_, _) => await StartAsync();
    }

    public AppServices Services => _svc;

    /// <summary>Asks the app to reopen as another account (null: whichever is left, or the first-run screen).</summary>
    internal event Action<string?, bool>? AccountSwitchRequested;

    /// <param name="fromPicker">True when the account was chosen on "Who's playing?": the new window carries on from that screen, syncing their library under their picture.</param>
    internal void SwitchAccount(string? accountId, bool fromPicker = false) { SaveWindowSize(); AccountSwitchRequested?.Invoke(accountId, fromPicker); }

    /// <summary>Asks the app to start over at "Who's playing?" (the account that was signed in has just been removed).</summary>
    internal event Action? WhoIsPlayingRequested;

    internal void AskWhoIsPlayingAgain() { SaveWindowSize(); WhoIsPlayingRequested?.Invoke(); }

    /// <summary>Shows the signed-in account (picture and name) in the top bar.</summary>
    internal void UpdateAccountChip()
    {
        if (_svc.ActiveAccount is not { } a) { Tabs.SetAccount("", null); return; }
        string? picture = a.HasAvatar ? AccountsMenu.PictureFor(_svc, a) : null;
        Tabs.SetAccount(a.Label, picture);
    }

    /// <summary>The device the player last used; changes the button names and pictures shown.</summary>
    public InputSource ActiveDevice => GlyphDevice;

    /// <summary>What buttons are drawn as: the account's Button style when it chose one, else the device used last.</summary>
    internal InputSource GlyphDevice => _svc.Settings.ButtonStyleChoice ?? _device;

    /// <summary>The Button style setting changed: draw every hint and picture again.</summary>
    internal void ButtonStyleChanged()
    {
        ShowHints();
        UpdateTabs();
        (ViewHost.Content as IView)?.OnDeviceChanged(GlyphDevice);
    }

    public bool UsingController => _device != InputSource.KeyboardMouse;

    /// <summary>True while a menu or message is open on top of the current screen.</summary>
    public bool HasDialogOpen => _dialogs.Count > 0;

    public string StatusMessage { get => StatusText.Text ?? ""; set => StatusText.Text = value; }

    // ---------- input ----------

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; return; }
        SetDevice(InputSource.KeyboardMouse);

        bool inText = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
        // While the on-screen keyboard is open, a physical keyboard types into it.
        ITextSink? sink = _dialogs.Count > 0 ? _dialogs.Peek() as ITextSink : null;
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
        GamepadInput pads = new(() => IsActive);
        if (!pads.Start()) { pads.Dispose(); return; }
        _pads = pads;
        pads.ActionRaised += OnAction;
        pads.QuitGameRequested += () => Play.StopRunningGame();   // hold Back + Start (Share + Options) to close a running game
        pads.DeviceUsed += SetDevice;
        // Before any input, show the button names of a pad that is already connected.
        if (pads.Connected is { } connected) SetDevice(connected);
    }

    // Right-click or the mouse "back" button acts like Esc (but leave text boxes alone).
    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        MouseButton button = e.InitialPressMouseButton;
        bool inText = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox;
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
        (ViewHost.Content as IView)?.OnDeviceChanged(GlyphDevice);
    }

    /// <summary>Feeds an action in as if it came from the keyboard or a controller (used by controller input and tests).</summary>
    public void OnAction(InputAction action)
    {
        if (_dialogs.Count > 0) { ((IInputHandler)_dialogs.Peek()).Handle(action); return; }
        if (OnMainPage && _barFocused) { HandleBar(action); return; }
        bool handled = (ViewHost.Content as IInputHandler)?.Handle(action) ?? false;
        if (!handled && OnMainPage) HandleMainPage(action);

        // The soundtrack button works on every screen: a view that doesn't use it leaves it to pause/resume.
        if (!handled && action == InputAction.Soundtrack) Soundtrack.TogglePause();
    }

    private void ToggleFullscreen()
    {
        bool on = WindowState != WindowState.FullScreen;
        if (on) { SaveWindowSize(); WindowState = WindowState.FullScreen; }
        else
        {
            // Back to a window: the size it had last time, in the middle of the screen.
            WindowState = WindowState.Normal;
            if (_svc.Settings.WindowWidth >= MinWidth && _svc.Settings.WindowHeight >= MinHeight) { Width = _svc.Settings.WindowWidth; Height = _svc.Settings.WindowHeight; }
            Avalonia.Threading.Dispatcher.UIThread.Post(CenterOnScreen, Avalonia.Threading.DispatcherPriority.Background);
        }
        _svc.Settings.Fullscreen = on;
        _svc.SaveSettings();
    }

    private readonly Avalonia.Threading.DispatcherTimer _sizeTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _sizeTimerHooked;

    /// <summary>Puts the window in the middle of the screen it is on.</summary>
    internal void CenterOnScreen()
    {
        if (WindowState != WindowState.Normal) return;
        Screen? screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        PixelRect area = screen.WorkingArea;
        Size size = FrameSize ?? ClientSize;
        int w = (int)Math.Round(size.Width * RenderScaling);
        int h = (int)Math.Round(size.Height * RenderScaling);
        Position = new PixelPoint(area.X + Math.Max(0, (area.Width - w) / 2), area.Y + Math.Max(0, (area.Height - h) / 2));
    }

    /// <summary>A window the player resized keeps that size the next time (a moment after they stop dragging, not at every pixel).</summary>
    private void RememberWindowSize()
    {
        if (WindowState != WindowState.Normal || !IsLoaded) return;
        if (!_sizeTimerHooked) { _sizeTimerHooked = true; _sizeTimer.Tick += (_, _) => { _sizeTimer.Stop(); SaveWindowSize(); }; }
        _sizeTimer.Stop();
        _sizeTimer.Start();
    }

    /// <summary>Writes the window's size to the settings now, if it is a window that was resized.</summary>
    internal void SaveWindowSize()
    {
        _sizeTimer.Stop();
        if (WindowState != WindowState.Normal || !IsLoaded) return;
        Size size = ClientSize;
        if (Math.Abs(size.Width - _svc.Settings.WindowWidth) < 0.5 && Math.Abs(size.Height - _svc.Settings.WindowHeight) < 0.5) return;
        _svc.Settings.WindowWidth = size.Width;
        _svc.Settings.WindowHeight = size.Height;
        _svc.SaveSettings();
    }

    // ---------- startup & navigation ----------

    /// <summary>Ask "Who's playing?" before opening the library whenever an account is saved, even if there is only one (set for a normal start-up).</summary>
    internal bool AskWhoIsPlaying { get; init; }

    /// <summary>
    /// True for the window opened when the program starts: it offers the app's own update first, before "Who's playing?" (and even with a single
    /// account). A window opened later by changing account does not check again.
    /// </summary>
    internal bool CheckAppUpdateAtStart { get; init; }

    /// <summary>The emulator update check is still to be made once the library is up; it passes on to the window an account change opens.</summary>
    internal bool EmulatorCheckPending { get; set; }

    private void StartEmulatorCheck()
    {
        if (!EmulatorCheckPending) return;
        EmulatorCheckPending = false;
        if (_svc.Settings.CheckForUpdates) _ = EmulatorUpdates.BackgroundAsync();
    }

    /// <summary>Set on the window opened for someone chosen on "Who's playing?": the screen is shown again with their picture busy while their library syncs.</summary>
    internal string? SyncProfileId { get; init; }

    private ProfilePickerView NewPicker() =>
        new(_svc, this, account => _ = ProfilePickedAsync(account), () => Navigate(new SetupView(_svc, this, addAccount: true)));

    private async Task StartAsync()
    {
        if (CheckAppUpdateAtStart && _svc.Settings.CheckForUpdates) await Updates.CheckAsync(askedByUser: false);
        if (_svc.Settings.IsConfigured && SyncProfileId is { } chosen && _svc.Accounts.Accounts.Any(a => a.Id == chosen))
        {
            ProfilePickerView picker = NewPicker();
            Navigate(picker);
            await OpenLibraryAsync(picker, chosen);
            return;
        }
        if (_svc.Settings.IsConfigured && AskWhoIsPlaying && _svc.Accounts.Accounts.Count >= 1)
        {
            Navigate(NewPicker());
            return;   // the library starts once someone is chosen
        }
        await StartCoreAsync();
        StartEmulatorCheck();   // in the background, once the library is up
    }

    /// <summary>Someone was chosen on the start-up screen: carry on as them (reopening as another account if it is not the last one used).</summary>
    private async Task ProfilePickedAsync(Core.Storage.AccountEntry account)
    {
        if (account.Id != _svc.ActiveAccount?.Id) { SwitchAccount(account.Id, fromPicker: true); return; }
        await OpenLibraryAsync(_stack.Peek() as ProfilePickerView, account.Id);
    }

    /// <summary>
    /// Opens the library for the person chosen. Their library is synced first, while "Who's playing?" stays up with everything but their
    /// picture faded and a turning sign over it, so the home page shows an up-to-date library; Back stops waiting for the sync.
    /// </summary>
    private async Task OpenLibraryAsync(ProfilePickerView? picker, string accountId)
    {
        bool sync = _svc.Settings.IsConfigured && _svc.Settings.AutoSyncOnStart && _svc.Client is not null;
        if (sync && picker is not null)
        {
            picker.ShowBusy(accountId, () => _syncCts?.Cancel());
            await SyncAsync(silentOnFailure: true);
        }
        await StartCoreAsync(sync: sync && picker is null);
        StartEmulatorCheck();
    }

    private async Task StartCoreAsync(bool sync = true)
    {
        if (!_svc.Settings.IsConfigured) { Navigate(new SetupView(_svc, this)); return; }

        CreatePages();
        ShowTab(0);
        UpdateAccountChip();
        _ = RefreshProfileAsync();
        if (sync && _svc.Settings.AutoSyncOnStart) await SyncAsync(silentOnFailure: true);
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
            NewLibraryPage(),
            NewEmulatorsPage(),
            NewSettingsPage(),
            NewAboutPage(),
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
        int page = Array.IndexOf(_pages, view);
        if (page >= 0) _tab = page;
        if (!OnMainPage) _barFocused = false;
        UpdateTabs();
        if (view is IView v) { _hints = v.Hints; ShowHints(); v.OnDeviceChanged(GlyphDevice); v.OnShown(); }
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

    private void ShowHints() => HintBar.Render(_barFocused ? BarHints : _hints, GlyphDevice);

    private void UpdateTabs()
    {
        Tabs.IsVisible = OnMainPage;
        Tabs.Set(_tab, _barFocused && OnMainPage, GlyphDevice);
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
        }
    }

    // ---------- soundtrack now-playing ----------

    private void UpdateNowPlaying()
    {
        SoundtrackPlayer s = Soundtrack;
        if (!s.IsActive)
        {
            NowPlaying.IsVisible = false;
            if (s.Error != null) StatusText.Text = "Soundtrack: " + s.Error;
            return;
        }

        string name = s.Rom is null ? "" : s.Rom.Title;
        string track = s.TrackCount > 1 ? $"  ·  track {s.TrackIndex + 1}/{s.TrackCount}" : "";
        string time = s.Duration > TimeSpan.Zero ? $"  {Clock(s.Position)} / {Clock(s.Duration)}" : s.State == SoundtrackState.Loading ? $"  {s.Source.ToLowerInvariant()}…" : "";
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
        ContentControl? top = _dialogs.Count > 0 ? _dialogs.Peek() : null;
        DialogHost.Content = top;
        DialogLayer.IsVisible = top is not null;

        bool menu = top is MenuPanel;   // the menu is a full-height panel docked to the right edge
        bool keyboard = top is OnScreenKeyboard;   // the keyboard sits at the bottom with a lighter scrim so the list behind stays visible
        bool playing = top is PlayingDialog;       // the "Playing" screen fills the window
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
        ChoiceDialog dlg = new(title, message, options, GlyphDevice, defaultIndex);
        PushDialog(dlg);
        try { return await dlg.Result; }
        finally { PopDialog(); }
    }

    /// <summary>Shows the "Playing" dialog for a game that is starting; dispose it when the game has closed.</summary>
    public PlayingDialog BeginPlaying(PlayingInfo info, Action stop)
    {
        PlayingDialog dlg = new(info, stop, PopDialog, GlyphDevice);
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>A question with notes that can be scrolled (see <see cref="NotesChoiceDialog"/>). Returns the chosen index, or -1.</summary>
    public async Task<int> ShowNotesChoiceAsync(string title, string header, IReadOnlyList<RommFrontend.Core.Updates.NoteBlock> notes, string[] options)
    {
        NotesChoiceDialog dlg = new(title, header, notes, options, GlyphDevice, Bounds.Height - 430);   // leaves room for the title, header and buttons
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
        int pick = await ChoiceAsync(title, message, 0, ["OK", "Send error report"]);
        if (pick == 1) await new ReportingFlow(_svc, this).ErrorAsync(title, message, info);
    }

    public ProgressDialog BeginProgress(string title)
    {
        ProgressDialog dlg = new(title, PopDialog, GlyphDevice);
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>Shows the on-screen keyboard; completes with the text and, if one was picked, the suggestion.</summary>
    public async Task<KeyboardResult> ShowKeyboardAsync(KeyboardOptions options)
    {
        OnScreenKeyboard keyboard = new(options, GlyphDevice);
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
        IJoystickReader? reader = source.Open(entry);
        if (reader is null)
        {
            await ChoiceAsync("Couldn't open the controller", "The system would not let this app read it. Another program may be using it exclusively.", "OK");
            return null;
        }
        ControllerTestDialog dialog = new(reader, entry.Title, GlyphDevice);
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
        ControllerConfigDialog dialog = new(_svc, platformSlug, platformTitle, (IPadProbe?)_pads ?? new NoPads(), GlyphDevice, emulatorName, emulatorUses);
        PushDialog(dialog);
        try { await dialog.Result; }
        finally { PopDialog(); }
    }

    /// <summary>The pad in use, for the value beside a platform's "Controller" row.</summary>
    internal RommFrontend.Core.Emulators.GamepadInfo? ActivePad => _pads?.Primary;

    /// <summary>Shows a vertical menu panel and returns the chosen index (-1 if closed).</summary>
    public async Task<int> ShowMenuAsync(string title, IReadOnlyList<MenuEntry> items, string? footer)
    {
        MenuPanel panel = new(title, items, footer, GlyphDevice);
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
        (string ServerUrl, string Username, string? ProtectedSecret, bool SecretIsToken) previous = (_svc.Settings.ServerUrl, _svc.Settings.Username, _svc.Settings.ProtectedSecret, _svc.Settings.SecretIsToken);
        _svc.Settings.ServerUrl = RommApiClient.NormalizeUrl(url);
        _svc.Settings.Username = user;
        _svc.Settings.SecretIsToken = isToken;
        _svc.Settings.SetSecret(secret);
        _svc.Connect();

        using (ProgressDialog progress = BeginProgress("Connecting"))
        {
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
    }

    /// <summary>Checks the details work, saves them as another account and reopens the app as it.</summary>
    public async Task AddAccountAsync(string url, string user, string secret, bool isToken)
    {
        using (ProgressDialog progress = BeginProgress("Connecting"))
        {
            try
            {
                progress.Report(("Contacting " + RommApiClient.NormalizeUrl(url), double.NaN));
                using (RommApiClient probe = new(url, user, secret, isToken))
                {
                    await probe.TestConnectionAsync(progress.Token);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                progress.Dispose();
                await ShowProblemAsync("Connection failed", ex.Message);
                return;
            }
            catch (OperationCanceledException) { return; }

            AccountEntry entry = _svc.AddAccount(url, user, secret, isToken);
            progress.Dispose();
            SwitchAccount(entry.Id);
        }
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
            int pick = await ChoiceAsync("Stop syncing?", "The library stays as it was until a sync finishes.", 0, ["Keep syncing", "Stop"]);
            if (pick == 1) _syncCts?.Cancel();
        }
        else if (_checkingEmulators)
        {
            int pick = await ChoiceAsync("Stop looking for emulator updates?", "Nothing is changed. You can look again from the menu.", 0, ["Keep looking", "Stop"]);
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
        bool sync = syncing ?? _syncing;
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


    /// <summary>The emulator updates screen (see <see cref="EmulatorUpdatesDialog"/>); dispose it to close it.</summary>
    internal EmulatorUpdatesDialog BeginEmulatorUpdates(IReadOnlyList<RommFrontend.Core.Emulators.EmulatorUpdate> updates)
    {
        EmulatorUpdatesDialog dialog = new(updates, PopDialog, GlyphDevice);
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
        using (CancellationTokenSource cts = _syncCts = new CancellationTokenSource())
        {
            CancellationToken ct = cts.Token;
            _syncing = true;
            RefreshSign();
            if (_svc.Library.Current?.Roms.Count is null or 0) ReloadPages();   // an empty library says it is syncing rather than asking for a sync
            try
            {
                Progress<string> status = new(OnSyncStatus);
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
    }

    /// <summary>Redraws every main page from the freshly synced library.</summary>
    private void ReloadPages()
    {
        if (_pages.Length == 0) return;
        foreach (Control page in _pages) (page as IReloadable)?.Reload();

        // The Search page lists every game, so it is simply rebuilt (and swapped in if it is the page underneath).
        Control old = _pages[SearchTab];
        GamesView fresh = NewSearchPage();
        _pages[SearchTab] = fresh;
        if (_stack.Count > 0 && _stack.Last() == old)
        {
            List<Control> items = _stack.Reverse().ToList();   // bottom first
            items[0] = fresh;
            _stack.Clear();
            foreach (Control item in items) _stack.Push(item);
            if (_stack.Count == 1) Show(fresh);
        }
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
        int pick = await ChoiceAsync("Quit RomM Frontend?", "Your library and downloaded games are kept for next time.", 1, ["Quit", "Stay"]);
        if (pick == 0) Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        try { SaveWindowSize(); } catch (IOException) { }
        _svc.ProfileChanged -= _profileChanged;
        try { _syncCts?.Cancel(); } catch (ObjectDisposedException) { }   // a sync still running has nothing to report to
        _svc.Presence.Dispose();   // takes the status off Discord
        Soundtrack.Dispose();      // before the controllers let go of SDL: sound streams must not outlive it
        _pads?.Dispose();
        _svc.Client?.Dispose();
        base.OnClosed(e);
    }
}
