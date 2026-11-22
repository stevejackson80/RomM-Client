using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>
/// The strip of main pages across the top: Home, Platforms, Collections, Search, Library, Emulators, Settings and About. The shoulder buttons (or Ctrl+Tab) move
/// between them; moving up from the top of a page puts the highlight on the bar itself.
/// </summary>
public sealed class TabBar : Border
{
    public static readonly (string Name, string Icon)[] Pages =
    [
        ("Home", "home"),
        ("Platforms", "platforms"),
        ("Collections", "collections"),
        ("Search", "search"),
        ("Library", "server"),
        ("Emulators", "chip"),
        ("Settings", "menu"),
        ("About", "info"),
    ];

    private int _selected;
    private bool _focused;
    private InputSource _device = InputSource.KeyboardMouse;

    /// <summary>The player clicked a page (index into <see cref="Pages"/>).</summary>
    public event Action<int>? PageClicked;

    /// <summary>The player clicked the signed-in account at the right of the bar.</summary>
    public event Action? AccountClicked;

    /// <summary>The player clicked the "Syncing" sign (to stop the sync).</summary>
    public event Action? SyncClicked;

    private readonly Border _sync;
    private readonly TextBlock _syncLabel = new() { Text = "Syncing", FontSize = 17, Foreground = Palette.Muted, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Control _syncIcon = Icons.Make("sync", 22, Palette.Accent, 2);
    private readonly RotateTransform _spin = new();
    private readonly System.Diagnostics.Stopwatch _spinClock = System.Diagnostics.Stopwatch.StartNew();
    private readonly DispatcherTimer _spinTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    /// <summary>Whether the "Syncing" sign is showing.</summary>
    public bool IsSyncing => _sync.IsVisible;

    /// <summary>What the "Syncing" sign says now (for tests).</summary>
    internal string SyncText => _syncLabel.Text ?? "";

    /// <summary>
    /// Shows or hides a turning icon and the word "Syncing" beside the account, so the library can sync in the background without
    /// a message covering the screen. <paramref name="stage"/> (what it is doing now) is the sign's tooltip.
    /// </summary>
    public void SetSyncing(bool on, string? stage = null, string label = "Syncing")
    {
        _sync.IsVisible = on;
        _syncLabel.Text = label;
        _syncWhat = label;
        ToolTip.SetTip(_sync, on ? Tip(stage) : null);
        if (on) _spinTimer.Start();
        else { _spinTimer.Stop(); _spin.Angle = 0; }
    }

    /// <summary>
    /// Says what the sync is doing now (the sign's tooltip). It never shows or hides the sign: progress reports reach the screen a
    /// moment after they are made, so one can arrive after the sync is over and must not bring the sign back.
    /// </summary>
    public void SetSyncStage(string stage)
    {
        if (_sync.IsVisible) ToolTip.SetTip(_sync, Tip(stage));
    }

    private string _syncWhat = "Syncing";

    /// <summary>The bar is too narrow for every page name, the account and the signs: only the page you are on keeps its name.</summary>
    private bool _compact;

    /// <summary>The width under which the bar goes compact (the names of eight pages, the shoulder buttons, the account and a sign).</summary>
    internal const double CompactBelow = 1700;

    /// <summary>Whether the bar is showing its compact form (tests).</summary>
    internal bool IsCompact => _compact;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        bool compact = e.NewSize.Width < CompactBelow;
        if (compact == _compact) return;
        _compact = compact;
        Render();
    }

    private string Tip(string? stage) => string.IsNullOrWhiteSpace(stage)
        ? (_syncWhat == "Syncing" ? "Syncing your library. Click to stop." : _syncWhat + ". Click to stop.")
        : stage + "\nClick to stop.";

    private string _accountLabel = "";
    private string? _accountPicture;

    /// <summary>Shows who is signed in (name and picture file, if there is one) beside the tabs.</summary>
    public void SetAccount(string label, string? pictureFile)
    {
        _accountLabel = label;
        _accountPicture = pictureFile;
        Render();
    }

    public TabBar()
    {
        Padding = new Thickness(48, 16, 48, 4);
        _syncIcon.RenderTransform = _spin;
        _spinTimer.Tick += (_, _) => _spin.Angle = Spinner.Angle(_spinClock);
        _sync = new Border
        {
            Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _syncIcon, _syncLabel } },
        }.Hand();
        _sync.PointerReleased += (_, _) => SyncClicked?.Invoke();
        Render();
    }

    public void Set(int selected, bool focused, InputSource device)
    {
        if (_selected == selected && _focused == focused && _device == device) return;
        _selected = selected;
        _focused = focused;
        _device = device;
        Render();
    }

    private void Render()
    {
        (_sync.Parent as Panel)?.Children.Remove(_sync);   // it lives on across redraws
        DockPanel row = new();

        if (_accountLabel.Length > 0)
        {
            Border who = new Border
            {
                Margin = new Thickness(0, 0, 14, 0), Padding = new Thickness(10, 4, 16, 4), CornerRadius = new CornerRadius(22),
                Background = Palette.PanelHi, VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new AvatarView(_accountLabel, _accountPicture, 32),
                        new TextBlock { Text = _accountLabel, FontSize = 17, Foreground = Palette.Fg, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis },
                    },
                },
            }.Hand();
            who.PointerReleased += (_, _) => AccountClicked?.Invoke();
            DockPanel.SetDock(who, Dock.Right);
            row.Children.Add(who);
        }

        DockPanel.SetDock(_sync, Dock.Right);   // after the account, so it sits to its left
        row.Children.Add(_sync);

        StackPanel tabs = new() { Orientation = Orientation.Horizontal };
        if (_device != InputSource.KeyboardMouse) tabs.Children.Add(Shoulder(Glyph.PageLeft, new Thickness(0, 0, 14, 0)));

        for (int i = 0; i < Pages.Length; i++)
        {
            int index = i;
            bool on = i == _selected;
            bool ring = on && _focused;
            StackPanel content = new() { Orientation = Orientation.Horizontal };
            content.Children.Add(Icons.Make(Pages[i].Icon, 20, on ? Palette.Accent : Palette.Muted, 1.8));
            if (!_compact || on)
                content.Children.Add(new TextBlock
                {
                    Text = Pages[i].Name, FontSize = 19, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal,
                    Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Foreground = on ? Palette.Fg : Palette.Muted,
                });
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(20), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 4, 0),
                Background = on ? Palette.PanelHi : Brushes.Transparent,
                BorderThickness = new Thickness(2.5), BorderBrush = ring ? Palette.Accent : Brushes.Transparent,
                Child = content,
            }.Hand();
            ToolTip.SetTip(pill, Pages[i].Name);
            pill.PointerReleased += (_, _) => PageClicked?.Invoke(index);
            tabs.Children.Add(pill);
        }

        if (_device != InputSource.KeyboardMouse) tabs.Children.Add(Shoulder(Glyph.PageRight, new Thickness(6, 0, 0, 0)));
        row.Children.Add(tabs);
        Child = row;
    }

    private Control Shoulder(Glyph glyph, Thickness margin)
    {
        Control v = HintBar.ButtonVisual(_device, glyph);
        v.Margin = margin;
        v.VerticalAlignment = VerticalAlignment.Center;
        return v;
    }
}
