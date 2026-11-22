using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// The controller test: shows every control of one joystick and lights each up as it is pressed or moved, writing everything down in a
/// <see cref="ControllerCapture"/>. The player goes through the whole pad; the capture, with the device's identity, is what is sent
/// with a report. Controller presses are not commands while it is open (so Back can be tested like any other button): it is finished
/// by holding any button for a few seconds, or with Enter, Esc or the mouse.
/// </summary>
internal sealed class ControllerTestDialog : ContentControl, IInputHandler
{
    /// <summary>How long a button must be held to finish the test from the pad.</summary>
    internal static readonly TimeSpan HoldToFinish = TimeSpan.FromSeconds(4);

    private static readonly IBrush Unseen = Palette.PanelHi;
    private static readonly IBrush SeenBrush = Palette.Hex("#1F6F3A");
    private static readonly IBrush NowBrush = Palette.Accent;

    private readonly IJoystickReader _reader;
    private readonly ControllerCapture _capture;
    private readonly TaskCompletionSource<ControllerCapture> _tcs = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<TimeSpan> _now;

    private readonly Dictionary<PadControl, Border> _controlChips = [];
    private readonly List<(Border Chip, TextBlock Text)> _buttonChips = [], _axisChips = [], _hatChips = [];
    private readonly TextBlock _progress = new() { FontSize = 20, Foreground = Palette.Fg };
    private readonly TextBlock _hold = new() { FontSize = 18, Foreground = Palette.Hex("#D29922"), MinHeight = 26 };
    private int _absent;
    private TimeSpan? _holdSince;
    private PadSnapshot _last = PadSnapshot.Empty;

    public Task<ControllerCapture> Result => _tcs.Task;

    internal ControllerCapture Capture => _capture;

    public ControllerTestDialog(IJoystickReader reader, string title, InputSource device, Func<TimeSpan>? clock = null)
    {
        _reader = reader;
        _capture = new ControllerCapture(reader.Details);
        _now = clock ?? (() => _clock.Elapsed);
        PadDetails d = reader.Details;

        StackPanel stack = new() { Width = 1000 };
        stack.Children.Add(new TextBlock { Text = "Controller test", FontSize = 34, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg });
        stack.Children.Add(new TextBlock { Text = title, FontSize = 20, Foreground = Palette.Muted, Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock
        {
            Text = $"UID {d.Guid}  ·  USB {d.VendorId:x4}:{d.ProductId:x4}  ·  {(d.IsGamepad ? "gamepad" + (d.GamepadType.Length > 0 ? " (" + d.GamepadType + ")" : "") : "not a gamepad to SDL")}  ·  {d.Buttons} buttons, {d.Axes} axes, {d.Hats} hats",
            FontSize = 15, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap,
        });
        stack.Children.Add(new TextBlock
        {
            Text = d.Known is { } known
                ? $"Known as: {known.Name}" + (known.Exact ? "" : " (a guess: same USB ids)") + (d.IsGamepad ? $"  ·  {_capture.ControlsExpected} of {ControllerCapture.ControlsTotal} controls expected" : "")
                : "Not in the controller database",
            FontSize = 15, Foreground = d.Known is null ? Palette.Hex("#D29922") : Palette.Hex("#3FB950"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
        });
        stack.Children.Add(new TextBlock
        {
            Text = "Press every button, push each stick and trigger all the way round and move the D-pad every way. Each one lights up when it has been seen; green means seen, blue means held now.",
            FontSize = 18, Foreground = Palette.Fg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 8),
        });
        stack.Children.Add(_progress);

        if (d.IsGamepad)
        {
            stack.Children.Add(Heading("Gamepad controls (as the app sees them)"));
            WrapPanel wrap = new();
            foreach (PadControl control in PadControls.All)
            {
                wrap.Children.Add(Chip(control.Label(), out Border? chip, out _, _controlChips, control));
                if (d.Known is not null && _capture.AbsentPerDatabase(control)) { chip.Opacity = 0.35; _absent++; }
            }
            if (_absent > 0) stack.Children.Add(new TextBlock { Text = "Dimmed controls are not on this pad, according to the controller database (press them anyway if you can).", FontSize = 14, Foreground = Palette.Muted });
            stack.Children.Add(wrap);
        }
        else stack.Children.Add(new TextBlock { Text = "SDL does not know this device as a gamepad, so only its raw buttons, axes and hats are shown.", FontSize = 16, Foreground = Palette.Hex("#D29922"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap });

        stack.Children.Add(Heading("Raw buttons"));
        stack.Children.Add(RawRow(d.Buttons, "B", _buttonChips));
        stack.Children.Add(Heading("Raw axes (sticks and triggers)"));
        stack.Children.Add(RawRow(d.Axes, "A", _axisChips));
        if (d.Hats > 0)
        {
            stack.Children.Add(Heading("Raw hats (a D-pad is often one)"));
            stack.Children.Add(RawRow(d.Hats, "H", _hatChips));
        }

        stack.Children.Add(_hold);
        Button done = DialogUi.PlainButton("Done", Finish);
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(done);
        stack.Children.Add(new TextBlock { Text = "To finish with the controller, hold any button for 4 seconds. With the keyboard, press Enter or Esc.", FontSize = 15, Foreground = Palette.Muted, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) });

        Content = new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(12), Padding = new Thickness(36, 28, 36, 24),
            Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = stack },
        };
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
        Poll();
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 19, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, Margin = new Thickness(0, 14, 0, 4) };

    /// <param name="width">A fixed width for chips whose text changes while the pad is moved: if they resized, the rows would wrap differently and the whole dialog would jump about.</param>
    private static Border Chip(string text, out Border chip, out TextBlock label, Dictionary<PadControl, Border>? into = null, PadControl? key = null, double width = 0)
    {
        label = new TextBlock { Text = text, FontSize = 16, Foreground = Palette.Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        chip = new Border { Background = Unseen, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5), Margin = new Thickness(0, 0, 8, 8), Child = label };
        if (width > 0) chip.Width = width;
        if (key is { } k) into?[k] = chip;
        return chip;
    }

    private static WrapPanel RawRow(int count, string prefix, List<(Border, TextBlock)> into)
    {
        WrapPanel wrap = new();
        if (count == 0) wrap.Children.Add(new TextBlock { Text = "none", FontSize = 16, Foreground = Palette.Muted });
        for (int i = 0; i < count; i++)
        {
            // buttons never change their text; an axis shows its value and range, a hat where it points and where it has been
            wrap.Children.Add(Chip(prefix + i, out Border? chip, out TextBlock? label, width: prefix == "A" ? 262 : prefix == "H" ? 420 : 0));
            into.Add((chip, label));
        }
        return wrap;
    }

    /// <summary>Reads the joystick once and updates what is shown.</summary>
    internal void Poll()
    {
        PadSnapshot look = _reader.Read();
        TimeSpan at = _now();
        _capture.Update(look, at);
        _last = look;

        foreach ((PadControl control, Border? chip) in _controlChips)
            chip.Background = look.Controls.Contains(control) ? NowBrush : _capture.Seen(control) ? SeenBrush : Unseen;

        for (int i = 0; i < _buttonChips.Count; i++)
            _buttonChips[i].Chip.Background = i < look.Buttons.Count && look.Buttons[i] ? NowBrush : _capture.ButtonSeen(i) ? SeenBrush : Unseen;

        for (int i = 0; i < _axisChips.Count; i++)
        {
            (short min, short max) = _capture.AxisRange(i);
            short value = i < look.Axes.Count ? look.Axes[i] : (short)0;
            _axisChips[i].Text.Text = $"A{i}  {value}   ({min} to {max})";
            _axisChips[i].Chip.Background = _capture.AxisMoved(i) ? SeenBrush : Unseen;
        }

        for (int i = 0; i < _hatChips.Count; i++)
        {
            byte now = i < look.Hats.Count ? look.Hats[i] : (byte)0;
            _hatChips[i].Text.Text = $"H{i}  {HatText(now)}  seen: {HatText((byte)_capture.HatMask(i))}";
            _hatChips[i].Chip.Background = now != 0 ? NowBrush : _capture.HatMask(i) != 0 ? SeenBrush : Unseen;
        }

        string gamepad = _reader.Details.IsGamepad ? $"Controls {_capture.ExpectedSeen} of {_capture.ControlsExpected}  ·  " : "";
        _progress.Text = $"{gamepad}Raw buttons {_capture.RawButtonsSeen} of {_buttonChips.Count}  ·  axes {_capture.RawAxesMoved} of {_axisChips.Count}" + (_hatChips.Count > 0 ? $"  ·  hats {_capture.HatsSeen} of {_hatChips.Count}" : "");

        // Holding any button for a few seconds finishes the test (the way out for someone with only a controller).
        bool held = look.Buttons.Any(b => b) || look.Controls.Count > 0 && look.Controls.Any(c => !c.IsAxis());
        if (!held) { _holdSince = null; _hold.Text = ""; return; }
        _holdSince ??= at;
        TimeSpan left = HoldToFinish - (at - _holdSince.Value);
        if (left <= TimeSpan.Zero) { Finish(); return; }
        _hold.Text = at - _holdSince.Value >= TimeSpan.FromSeconds(1) ? $"Keep holding to finish… {Math.Ceiling(left.TotalSeconds)}" : "";
    }

    private static string HatText(byte mask) => mask == 0 ? "centre" : ControllerCapture.HatName(mask);

    /// <summary>Stops the test and hands back what was seen.</summary>
    internal void Finish()
    {
        _timer.Stop();
        _tcs.TrySetResult(_capture);
    }

    public bool Handle(InputAction action)
    {
        // Presses on the pad are not commands while this is open; these come from the keyboard.
        if (action is InputAction.Accept or InputAction.Back or InputAction.Menu) Finish();
        return true;
    }

    // ------------------------------------------------------------------ for tests

    internal IReadOnlyList<string> ChipColours => _controlChips.Values.Select(c => c.Background == SeenBrush ? "seen" : c.Background == NowBrush ? "now" : "unseen").ToList();
    internal string Progress => _progress.Text ?? "";
    internal int AbsentChips => _absent;
    internal string HoldText => _hold.Text ?? "";
    internal bool Finished => _tcs.Task.IsCompleted;
}
