using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>"Who's playing?": shown at every start-up, even with only one account saved (its Add account tile is then the way to add another), one big picture per account.</summary>
public sealed class ProfilePickerView : UserControl, IView
{
    private const double Picture = 150;

    private readonly IReadOnlyList<AccountEntry> _accounts;
    private readonly Action<AccountEntry> _picked;
    private readonly Action _addAccount;
    private readonly MainWindow _host;
    private readonly List<(Border Ring, TextBlock Name)> _tiles = new();
    private readonly List<(Control Tile, Control Cover)> _covers = new();
    private readonly Control _title;
    private readonly Avalonia.Media.RotateTransform _spin = new();
    private readonly System.Diagnostics.Stopwatch _spinClock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Avalonia.Threading.DispatcherTimer _spinTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private bool _busy;
    private int _index;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Choose", Glyph.Confirm),
        new("Quit", Glyph.Back),
    ];

    internal ProfilePickerView(AppServices services, MainWindow host, Action<AccountEntry> picked, Action addAccount)
    {
        _host = host;
        _accounts = services.Accounts.Accounts;
        _picked = picked;
        _addAccount = addAccount;
        string? activeId = services.ActiveAccount?.Id;
        _index = Math.Max(0, _accounts.ToList().FindIndex(a => a.Id == activeId));   // whoever played last
        _spinTimer.Tick += (_, _) => _spin.Angle = Ui.Spinner.Angle(_spinClock);

        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        for (int i = 0; i < _accounts.Count; i++)
        {
            AccountEntry account = _accounts[i];
            AvatarView picture = new(account.Label, account.HasAvatar ? AccountsMenu.PictureFor(services, account) : null, Picture);
            row.Children.Add(Tile(i, picture, account.Label, account.Host));
        }
        Border plus = new()
        {
            Width = Picture, Height = Picture, CornerRadius = new CornerRadius(Picture / 2), Background = Palette.PanelHi,
            Child = Icons.Make("plus", 56, Palette.Muted, 2.2),
        };
        row.Children.Add(Tile(_accounts.Count, plus, "Add account", ""));

        _title = new TextBlock { Text = "Who's playing?", FontSize = 52, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 56) };
        FadeOnChange(_title);
        Content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                _title,
                new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, Content = row, MaxWidth = 1400 },
            },
        };
        Highlight();
    }

    private Control Tile(int index, Control picture, string name, string detail)
    {
        // The picture sits inside a ring that lights up on the highlighted tile.
        // While the chosen person's library is syncing, a turning sign covers their picture.
        Border cover = new()
        {
            IsVisible = false, IsHitTestVisible = false, CornerRadius = new CornerRadius(Picture / 2), Background = new SolidColorBrush(Color.FromArgb(205, 0, 0, 0)),
            Child = new Border { RenderTransform = _spin, Child = Icons.Make("sync", 64, Palette.Fg, 2.4), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        Border ring = new()
        {
            Padding = new Thickness(6), CornerRadius = new CornerRadius((Picture + 12) / 2), BorderThickness = new Thickness(5),
            BorderBrush = Brushes.Transparent, Child = new Grid { Children = { picture, cover } }, HorizontalAlignment = HorizontalAlignment.Center,
        };
        TextBlock label = new() { Text = name, FontSize = 26, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210, Margin = new Thickness(0, 14, 0, 0) };
        _tiles.Add((ring, label));

        StackPanel column = new() { Width = 230, Margin = new Thickness(10, 0), Children = { ring, label } };
        FadeOnChange(column);
        if (detail.Length > 0)
            column.Children.Add(new TextBlock { Text = detail, FontSize = 15, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210, Margin = new Thickness(0, 2, 0, 0) });

        Border tile = new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 8), Child = column }.Hand();
        _covers.Add((column, cover));
        // The highlight follows the mouse only when it really moves (a resting pointer must not override the controller).
        tile.PointerMoved += (_, _) => { if (!_busy && _index != index) { _index = index; Highlight(); } };
        tile.PointerReleased += (_, _) => Choose(index);
        return tile;
    }

    private void Highlight()
    {
        for (int i = 0; i < _tiles.Count; i++)
        {
            bool on = i == _index;
            _tiles[i].Ring.BorderBrush = on ? Palette.Accent : Brushes.Transparent;
            _tiles[i].Ring.RenderTransform = on ? new ScaleTransform(1.06, 1.06) : null;
            _tiles[i].Name.Foreground = on ? Palette.Fg : Palette.Muted;
        }
    }

    private static void FadeOnChange(Control c) =>
        c.Transitions = [new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(500) }];

    /// <summary>
    /// Someone was chosen and their library is being synced: everything but their picture fades away and a turning sign covers it.
    /// Back (the only key that works meanwhile) stops waiting for the sync.
    /// </summary>
    internal void ShowBusy(string accountId, Action stopWaiting)
    {
        int chosen = _accounts.ToList().FindIndex(a => a.Id == accountId);
        if (chosen < 0) return;
        _busy = true;
        _stopWaiting = stopWaiting;
        _index = chosen;
        Highlight();
        _title.Opacity = 0.1;
        for (int i = 0; i < _covers.Count; i++)
        {
            _covers[i].Tile.Opacity = i == chosen ? 1 : 0.1;
            _covers[i].Cover.IsVisible = i == chosen;
        }
        _spinTimer.Start();
    }

    private Action? _stopWaiting;

    /// <summary>True while a chosen person's library is syncing under this screen (tests).</summary>
    internal bool IsBusy => _busy;

    private void Choose(int index)
    {
        if (_busy) return;
        if (index < _accounts.Count) _picked(_accounts[index]);
        else _addAccount();
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _spinTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public void OnDeviceChanged(InputSource device) { }

    public void OnShown() { }

    public bool Handle(InputAction action)
    {
        if (_busy)
        {
            if (action == InputAction.Back) _stopWaiting?.Invoke();
            return true;
        }
        switch (action)
        {
            case InputAction.Left: _index = Math.Max(0, _index - 1); Highlight(); return true;
            case InputAction.Right: _index = Math.Min(_tiles.Count - 1, _index + 1); Highlight(); return true;
            case InputAction.Accept: Choose(_index); return true;
            case InputAction.Back: _ = _host.ConfirmQuitAsync(); return true;
        }
        return true;   // nothing else works on this screen
    }
}
