using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// Sets up a gamepad for one platform: the pad in the player's hands on the left, drawn as an outline, above the platform's own
/// controller; and a list of the platform's controls, each with the control of the pad that drives it. With nothing chosen every
/// control is the platform's default, a best guess at where it belongs. A control is changed by choosing it and pressing the button
/// on the pad (or with Left and Right), and every change is saved at once. Only the controller the player is using (the one that
/// last gave a command) is set up; each pad keeps its own choices.
/// </summary>
internal sealed class ControllerConfigDialog : ContentControl, IInputHandler
{
    /// <summary>How long the screen waits for a press when asked to listen.</summary>
    internal static readonly TimeSpan ListenFor = TimeSpan.FromSeconds(8);

    internal sealed record PadEntry(GamepadInfo Info, bool Connected);

    private readonly AppServices _svc;
    private readonly string _platform;
    private readonly PlatformController _controller;
    private readonly IPadProbe _probe;
    private readonly TaskCompletionSource _tcs = new();
    private readonly List<PadEntry> _pads = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };


    private readonly ControllerDiagram _theirs;
    private readonly Art? _art;
    private readonly TextBlock _yourName = new() { FontSize = 18, Foreground = Palette.Muted };
    private readonly TextBlock _readout = new() { FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, MinHeight = 34, Margin = new Thickness(0, 14, 0, 6) };
    private readonly StackPanel _rows = new();
    private ScrollViewer? _scroll;
    private readonly TextBlock _note = new() { FontSize = 16, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, MinHeight = 44 };
    private readonly List<(Border Row, TextBlock Label, TextBlock Value, ContentControl Icon)> _lines = [];

    private int _row;          // 0 = the pad chooser, 1..n = the platform's controls and switches, then the button style, then reset
    private bool _listening;
    private DateTime _listenUntil;
    private HashSet<PadControl> _ignore = [];

    public Task Result => _tcs.Task;

    public ControllerConfigDialog(AppServices svc, string platformSlug, string platformTitle, IPadProbe probe, InputSource device, string? emulatorName = null, bool emulatorUses = true)
    {
        _svc = svc;
        _platform = platformSlug;
        _controller = PlatformControllers.For(platformSlug);
        _art = ControllerArt.For(platformSlug);
        _theirs = new ControllerDiagram(_art,
            leftStick: _controller.Slots.Any(s => s.Id.StartsWith("ls_") || s.Id is "l3" or "lsc"), rightStick: _controller.Slots.Any(s => s.Id.StartsWith("rs_") || s.Id is "r3" or "rsc"));
        _probe = probe;
        _timer.Tick += (_, _) => Listen();

        // Only the controller in the player's hands (the one that last gave a command) is set up, and only while it is connected.
        if ((probe.Active ?? probe.Attached.FirstOrDefault()) is { } inUse) _pads.Add(new(inUse, true));


        if (_art is null) foreach (var slot in _controller.Slots) _theirs.ShowPlace(slot.Id, slot.Default);   // drawn where the control sits on the standard layout

        // ----- left: the platform's controller, with what each control of it uses
        var left = new StackPanel { Width = 540, Margin = new Thickness(0, 0, 36, 0) };
        left.Children.Add(Title(_controller.Name));
        left.Children.Add(_yourName);
        left.Children.Add(new Viewbox { Width = 540, Height = 353, Child = _theirs, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        left.Children.Add(_readout);
        left.Children.Add(new TextBlock
        {
            Text = "Each control shows the button of your pad it uses, drawn the way it is printed on your pad (Xbox, PlayStation or Nintendo style). D, L and R with an arrow are the D-pad and the sticks. Changed controls are yellow.",
            FontSize = 15, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap,
        });

        // ----- right: the list
        var right = new Grid { Width = 560, Height = 690, RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto") };
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Controller · " + platformTitle, FontSize = 32, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, TextWrapping = TextWrapping.Wrap });
        if (emulatorName is not null)
            heading.Children.Add(new TextBlock
            {
                Text = SupportText(emulatorName, emulatorUses), FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                Foreground = emulatorUses ? Palette.Muted : Palette.Hex("#D29922"),
            });
        right.Children.Add(heading);

        if (_pads.Count == 0)
        {
            var none = new TextBlock
            {
                Text = "No controller is connected. Connect one, press a button on it and open this screen again to set it up for this platform. Until then every control is where the platform expects it.",
                FontSize = 20, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 24, 0, 0),
            };
            Grid.SetRow(none, 1);
            right.Children.Add(none);
        }
        else
        {
            for (var i = 0; i < _controller.Slots.Count + _controller.Toggles.Count + 3; i++) _rows.Children.Add(BuildRow(i));
            _scroll = new ScrollViewer
            {
                Content = _rows, Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(0, 0, 14, 0),
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Visible, AllowAutoHide = false,   // always shown, so it is clear there is more
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            };
            Grid.SetRow(_scroll, 1);
            right.Children.Add(_scroll);
        }
        Grid.SetRow(_note, 2);
        _note.Margin = new Thickness(0, 10, 0, 0);
        right.Children.Add(_note);

        var hints = new HintBar { Margin = new Thickness(0, 12, 0, 0) };
        hints.Render([new("Choose", Glyph.Move), new("Set", Glyph.Confirm), new("Reset control", Glyph.Options), new("Done", Glyph.Back)], device);
        Grid.SetRow(hints, 3);
        right.Children.Add(hints);

        var layout = new StackPanel { Orientation = Orientation.Horizontal };
        layout.Children.Add(left);
        layout.Children.Add(right);

        Content = new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(12), Padding = new Thickness(36, 28, 36, 24),
            Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = layout },
        };
        Refresh();
    }

    private static TextBlock Title(string text, double top = 0) => new()
    {
        Text = text, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Palette.Fg, Margin = new Thickness(0, top, 0, 2), TextWrapping = TextWrapping.Wrap,
    };

    private static Viewbox Fit(ControllerDiagram d) => new() { Width = 420, Height = 275, Child = d, Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

    private Border BuildRow(int index)
    {
        var label = new TextBlock { FontSize = 20, Foreground = Palette.Fg, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var value = new TextBlock
        {
            FontSize = 17, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, Margin = new Thickness(16, 0, 0, 0),
        };
        var icon = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        var line = new DockPanel();
        var valueSide = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, value } };   // the picture of the button, then its name
        DockPanel.SetDock(valueSide, Dock.Right);
        line.Children.Add(valueSide);
        line.Children.Add(label);
        var row = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(16, 9), Margin = new Thickness(0, 2), Child = line, Background = Brushes.Transparent }.Hand();
        row.PointerMoved += (_, _) => { if (_row != index && !_listening) { _row = index; Refresh(); } };
        row.PointerReleased += (_, _) => { _row = index; Refresh(); Handle(InputAction.Accept); };
        _lines.Add((row, label, value, icon));
        return row;
    }

    // ------------------------------------------------------------------ state

    private PadEntry? Pad => _pads.Count == 0 ? null : _pads[0];
    private int SlotCount => _controller.Slots.Count;

    private ControllerSlot? SelectedSlot => _row >= 1 && _row <= SlotCount ? _controller.Slots[_row - 1] : null;

    private ControllerToggle? SelectedToggle => _row > SlotCount && _row <= SlotCount + _controller.Toggles.Count ? _controller.Toggles[_row - SlotCount - 1] : null;

    /// <summary>The row after the controls and switches: how this pad's buttons are labelled (Auto, Xbox, PlayStation or Nintendo).</summary>
    private bool OnStyleRow => _row == SlotCount + _controller.Toggles.Count + 1;

    private static readonly InputSource?[] StyleChoices = [null, InputSource.Xbox, InputSource.PlayStation, InputSource.Nintendo];

    private static string StyleName(InputSource style) => style switch { InputSource.PlayStation => "PlayStation", InputSource.Nintendo => "Nintendo", _ => "Xbox" };

    /// <summary>The value written on the "Button style" row.</summary>
    internal static string StyleText(GamepadInfo pad) => pad.StyleChoice is { } chosen ? StyleName(chosen) : $"Auto ({StyleName(pad.AutoGlyphs)})";

    private void SetStyle(InputSource? style)
    {
        if (Pad is not { } p) return;
        _svc.Settings.SetControllerStyle(p.Info.Key, p.Info.Name, style);
        _svc.SaveSettings();
        _pads[0] = p with { Info = p.Info with { StyleChoice = style } };
        Refresh();
    }

    private void StepStyle(int by)
    {
        if (Pad is not { } p) return;
        var at = Array.IndexOf(StyleChoices, p.Info.StyleChoice);
        SetStyle(StyleChoices[(at + by + StyleChoices.Length) % StyleChoices.Length]);
    }

    private bool ToggleOn(ControllerToggle toggle) => Pad is { } p && ControllerMap.ToggleOn(_svc.Settings, p.Info, _platform, toggle.Id);

    private void FlipToggle(ControllerToggle toggle)
    {
        if (Pad is not { } p) return;
        _svc.Settings.SetControllerToggle(p.Info.Key, p.Info.Name, _platform, toggle.Id, !ToggleOn(toggle));
        _svc.SaveSettings();
        Refresh();
    }


    private PadControl ControlOf(ControllerSlot slot) => ControllerMap.Resolve(_svc.Settings, Pad?.Info, _platform, slot);

    private void Choose(ControllerSlot slot, PadControl control)
    {
        if (Pad is not { } pad) return;
        // Choosing what it is already is the same as having made no choice, so the list says "default" again.
        _svc.Settings.SetControllerChoice(pad.Info.Key, pad.Info.Name, _platform, slot.Id, control == slot.Default ? null : control);
        _svc.SaveSettings();
    }

    /// <summary>The line under the title: whether the emulator that plays this platform uses the choices.</summary>
    internal static string SupportText(string emulatorName, bool uses) =>
        uses ? $"Used by {emulatorName}." : $"{emulatorName} doesn't use these choices yet. They are kept for when it does.";

    /// <summary>The value beside the "Controller" row of a platform's options.</summary>
    internal static string Summary(int changed, bool padConnected) =>
        changed > 0 ? $"{changed} changed" : padConnected ? "Defaults" : "No controller connected";

    /// <summary>The value written beside a control in the list.</summary>
    internal static string ValueText(ControllerSlot slot, PadControl control, InputSource style = InputSource.Xbox) =>
        control == slot.Default ? PadGlyphs.Name(style, control) + " · default" : PadGlyphs.Name(style, control);

    /// <summary>The style the pad being set up is drawn in (its buttons are called A, Circle, B... accordingly).</summary>
    private InputSource Style => Pad?.Info.Glyphs ?? InputSource.Xbox;

    // ------------------------------------------------------------------ drawing

    private void Refresh()
    {
        if (Pad is not { } pad)
        {
            _yourName.Text = "No controller connected";
            foreach (var slot in _controller.Slots) _theirs.Set(slot.Id, PadGlyphs.Caption(InputSource.Xbox, slot.Default), SpotState.Assigned, HintBar.PadVisual(InputSource.Xbox, slot.Default));
            _readout.Text = "";
            _note.Text = "";
            return;
        }

        _yourName.Text = "Set up for " + pad.Info.DisplayName;

        // the platform's controller: each control shows the control of the pad that drives it; the selected one is lit, changed ones are yellow
        var selected = SelectedSlot;
        var style = Style;
        foreach (var slot in _controller.Slots)
        {
            var control = ControlOf(slot);
            _theirs.Set(slot.Id, PadGlyphs.Caption(style, control), slot == selected ? SpotState.Selected : control != slot.Default ? SpotState.Changed : SpotState.Assigned, HintBar.PadVisual(style, control));
        }
        _readout.Text = selected is { } s
            ? $"{s.Label}  →  {PadGlyphs.Name(style, ControlOf(s))}" + (ControlOf(s) != s.Default ? "  (changed)" : "")
            : SelectedToggle is { } t ? $"{t.Label}: {(ToggleOn(t) ? "on" : "off")}" : "";

        // the list
        for (var i = 0; i < _lines.Count; i++)
        {
            var (row, label, value, icon) = _lines[i];
            icon.Content = null;
            if (i == 0)
            {
                label.Text = "Controller";
                value.Text = pad.Info.DisplayName;
            }
            else if (i <= SlotCount)
            {
                var slot = _controller.Slots[i - 1];
                label.Text = slot.Label;
                value.Text = _listening && i == _row ? "Press a button…" : ValueText(slot, ControlOf(slot), style);
                if (!(_listening && i == _row)) icon.Content = HintBar.PadVisual(style, ControlOf(slot));
            }
            else if (i <= SlotCount + _controller.Toggles.Count)
            {
                var toggle = _controller.Toggles[i - SlotCount - 1];
                label.Text = toggle.Label;
                value.Text = ToggleOn(toggle) ? "On" : "Off";
            }
            else if (i == SlotCount + _controller.Toggles.Count + 1)
            {
                label.Text = "Button style";
                value.Text = StyleText(pad.Info);
            }
            else
            {
                var changed = ControllerMap.Changed(_svc.Settings, pad.Info, _platform);
                label.Text = "Reset to defaults";
                value.Text = changed == 0 ? "Nothing changed" : $"{changed} changed";
            }
            var on = i == _row;
            row.Background = on ? Palette.Accent : Brushes.Transparent;
            label.Foreground = on ? Brushes.Black : Palette.Fg;
            value.Foreground = on ? Brushes.Black : Palette.Muted;
        }
        if (_lines.Count > 0)
        {
            _lines[_row].Row.BringIntoView();
            if (_row == 0) _scroll?.ScrollToHome();
            else if (_row == _lines.Count - 1) _scroll?.ScrollToEnd();
        }

        _note.Text = NoteText(pad);
    }

    private string NoteText(PadEntry pad)
    {
        if (_listening) return $"Press the button, trigger or stick on your controller you want for {SelectedSlot?.Label}. Esc to cancel.";
        if (_row == 0) return "This is the controller you are using. Each controller keeps its own choices for every platform.";
        if (SelectedSlot is not null)
            return pad.Connected
                ? "Press Select, then the button you want on your controller. Left and Right also step through the choices."
                : "This controller is not connected, so use Left and Right to choose a control.";
        if (SelectedToggle is not null) return "Select, Left or Right turns it on or off. Y puts it back off.";
        if (OnStyleRow) return "How the buttons of this controller are named and drawn: Xbox, PlayStation or Nintendo. Auto goes by what the controller is; pick one if it is wrong. Select, Left or Right changes it. Y puts it back to Auto.";
        return "Puts every control back to where this platform expects it, for this controller only.";
    }

    // ------------------------------------------------------------------ listening for a press

    private void StartListening()
    {
        if (Pad is not { Connected: true } pad || SelectedSlot is null) return;
        _listening = true;
        _listenUntil = DateTime.UtcNow + ListenFor;
        _ignore = _probe.Pressed(pad.Info).ToHashSet();   // anything already held is not the answer
        _probe.NavigationEnabled = false;                 // so the press is not also a move or a Back
        _timer.Start();
        Refresh();
    }

    private bool _releasing;
    private DateTime _releaseUntil;

    /// <summary>
    /// Ends the wait. When it ended because a button was pressed, controller navigation stays off until the pad has been let go of:
    /// the press that was just taken as the answer is still down, and the moment navigation came back it would be read as a command
    /// too (the pad's A button, which is Back, closed this screen).
    /// </summary>
    private void StopListening(bool pressedAnswer = false)
    {
        if (!_listening) return;
        _listening = false;
        if (pressedAnswer && Pad is { } pad && _probe.Pressed(pad.Info).Count > 0)
        {
            _releasing = true;
            _releaseUntil = DateTime.UtcNow + TimeSpan.FromSeconds(3);   // the timer keeps running until then
        }
        else
        {
            _timer.Stop();
            _probe.NavigationEnabled = true;
        }
        Refresh();
    }

    private void FinishReleasing()
    {
        _releasing = false;
        _timer.Stop();
        _probe.NavigationEnabled = true;
    }

    /// <summary>Called by the timer: takes the first control that is newly pressed, or gives up after <see cref="ListenFor"/>.</summary>
    internal void Listen()
    {
        if (_releasing)
        {
            if (Pad is not { } p || _probe.Pressed(p.Info).Count == 0 || DateTime.UtcNow >= _releaseUntil) FinishReleasing();
            return;
        }
        if (!_listening || Pad is not { } pad || SelectedSlot is not { } slot) { StopListening(); return; }
        var held = _probe.Pressed(pad.Info);
        _ignore.IntersectWith(held);   // a control that was let go of counts again
        var pressed = held.Where(c => !_ignore.Contains(c)).OrderBy(c => c).FirstOrDefault(c => true, (PadControl)(-1));
        if (pressed != (PadControl)(-1))
        {
            Choose(slot, pressed);
            StopListening(pressedAnswer: true);
        }
        else if (DateTime.UtcNow >= _listenUntil) StopListening();
    }

    // ------------------------------------------------------------------ input

    public bool Handle(InputAction action)
    {
        if (_listening)
        {
            if (action == InputAction.Back) StopListening();   // the keyboard's Esc (a pad's presses are being read as answers instead)
            return true;
        }

        switch (action)
        {
            case InputAction.Up: if (_lines.Count > 0) { _row = Math.Max(0, _row - 1); Refresh(); } break;
            case InputAction.Down: if (_lines.Count > 0) { _row = Math.Min(_lines.Count - 1, _row + 1); Refresh(); } break;
            case InputAction.Left: Step(-1); break;
            case InputAction.Right: Step(1); break;
            case InputAction.Accept:
                if (SelectedSlot is not null) StartListening();
                else if (SelectedToggle is { } toggleToFlip) FlipToggle(toggleToFlip);
                else if (_row == _lines.Count - 1 && _lines.Count > 0) Reset();
                else Step(1);
                break;
            case InputAction.Options:
                if (SelectedSlot is { } slot) { Choose(slot, slot.Default); Refresh(); }
                else if (SelectedToggle is { } toggleOff && ToggleOn(toggleOff)) FlipToggle(toggleOff);
                else if (OnStyleRow) SetStyle(null);
                break;
            case InputAction.Back or InputAction.Menu: Close(); break;
        }
        return true;   // modal: swallow everything
    }

    /// <summary>Left or Right: on the controller row, another pad; on a control, the next control of the pad.</summary>
    private void Step(int by)
    {
        if (_lines.Count == 0) return;
        if (_row == 0) return;
        if (SelectedToggle is { } toggle) { FlipToggle(toggle); return; }
        if (OnStyleRow) { StepStyle(by); return; }
        if (SelectedSlot is not { } slot) return;
        var all = PadControls.All;
        var next = all[(all.ToList().IndexOf(ControlOf(slot)) + by + all.Count) % all.Count];
        Choose(slot, next);
        Refresh();
    }

    private void Reset()
    {
        if (Pad is not { } pad) return;
        _svc.Settings.ClearControllerChoices(pad.Info.Key, _platform);
        _svc.SaveSettings();
        Refresh();
    }

    private void Close()
    {
        StopListening();
        if (_releasing) FinishReleasing();
        _tcs.TrySetResult();
    }

    // ------------------------------------------------------------------ for tests

    internal int Row => _row;
    internal bool Listening => _listening;
    internal string Note => _note.Text ?? "";
    internal IReadOnlyList<string> RowValues => _lines.Select(l => l.Value.Text ?? "").ToList();
    internal ControllerDiagram Theirs => _theirs;
    internal string Readout => _readout.Text ?? "";
}
