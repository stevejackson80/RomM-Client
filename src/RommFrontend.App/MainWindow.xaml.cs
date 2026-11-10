using System.Windows;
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
    private PlatformsView? _platforms;

    public PlayService Play { get; }

    public MainWindow(AppServices svc)
    {
        InitializeComponent();
        _svc = svc;
        Play = new PlayService(svc, this);
        _input = new InputRouter(this);
        _input.ActionRaised += OnAction;
        _input.ActiveDeviceChanged += _ => ShowHints();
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
    private void ShowHints() => HintBar.Render(_hints, _input.ActiveDevice);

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

        _platforms = new PlatformsView(_svc, this);
        Navigate(_platforms);
        if (_svc.Settings.AutoSyncOnStart) await SyncAsync(silentOnFailure: true);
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
        if (view is IView v) { _hints = v.Hints; ShowHints(); v.OnShown(); }
    }

    private void OnAction(InputAction action)
    {
        if (_dialogs.Count > 0) { ((IInputHandler)_dialogs.Peek()).Handle(action); return; }
        (ViewHost.Content as IInputHandler)?.Handle(action);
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
        DialogLayer.Visibility = top is null ? Visibility.Collapsed : Visibility.Visible;

        // The keyboard sits at the bottom with a lighter scrim so the list behind stays visible while typing.
        var keyboard = top is OnScreenKeyboard;
        DialogHost.VerticalAlignment = keyboard ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        DialogHost.Margin = keyboard ? new Thickness(0, 0, 0, 24) : new Thickness(0);
        DialogLayer.Background = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromArgb(keyboard ? (byte)0x66 : (byte)0xCC, 0, 0, 0));

        _input.CaptureText = top is ITextSink; // a physical keyboard then types into the on-screen keyboard
    }

    /// <summary>True when the last input came from a gamepad, so text entry should use the on-screen keyboard.</summary>
    public bool UsingController => _input.ActiveDevice != InputSource.KeyboardMouse;

    public async Task<KeyboardResult> ShowKeyboardAsync(KeyboardOptions options)
    {
        var osk = new OnScreenKeyboard(options, _input.ActiveDevice);
        PushDialog(osk);
        try { return await osk.Result; }
        finally { PopDialog(); }
    }

    /// <returns>Chosen option index, or -1 if dismissed with Back.</returns>
    public async Task<int> ChoiceAsync(string title, string message, params string[] options)
    {
        var dlg = new ChoiceDialog(title, message, options);
        PushDialog(dlg);
        try { return await dlg.Result; }
        finally { PopDialog(); }
    }

    public ProgressDialog BeginProgress(string title)
    {
        ProgressDialog? dlg = null;
        dlg = new ProgressDialog(title, () => PopDialog());
        PushDialog(dlg);
        return dlg;
    }

    /// <summary>Hide our window and stop reading the pad while an emulator owns the screen.</summary>
    public void SetGameRunning(bool running)
    {
        _input.Enabled = !running;
        if (running)
        {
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

        _platforms = new PlatformsView(_svc, this);
        _stack.Clear();
        Navigate(_platforms);
        await SyncAsync(silentOnFailure: false);
    }

    public async Task SyncAsync(bool silentOnFailure)
    {
        if (_svc.Client is null) return;
        using var progress = BeginProgress("Syncing library");
        try
        {
            var status = new Progress<string>(s => progress.Report((s, double.NaN)));
            await _svc.Library.SyncAsync(_svc.Client, status, progress.Token);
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
        finally { _platforms?.Reload(); }
    }

    public async Task ShowMainMenuAsync()
    {
        var size = _svc.Cache.GetCacheSizeBytes() / 1048576.0;
        var pick = await ChoiceAsync("Menu", $"Cache size: {size:0.#} MB", "Sync library", "Server settings", "Toggle fullscreen", "Quit", "Close");
        switch (pick)
        {
            case 0: await SyncAsync(silentOnFailure: false); break;
            case 1: Navigate(new SetupView(_svc, this)); break;
            case 2: ApplyFullscreen(!IsFullscreen); break;
            case 3: Application.Current.Shutdown(); break;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _input.Dispose();
        _svc.Client?.Dispose();
        base.OnClosed(e);
    }
}
