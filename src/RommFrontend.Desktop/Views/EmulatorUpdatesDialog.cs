using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// The emulator updates screen. First a list of what has a newer build, each ticked to be updated (Accept ticks or unticks a row; Options
/// ticks or unticks all). Then, once the player chooses to update, the same list shows each one downloading at its own pace, and finally how
/// each one went. Back (or the Not now button) closes it before anything starts; during the downloads Back stops them.
/// </summary>
public sealed class EmulatorUpdatesDialog : ContentControl, IInputHandler, IDisposable
{
    /// <summary>Which part of the emulator updates dialog is showing.</summary>
    private enum Mode { Choose, Running, Done }

    /// <summary>One emulator update in the dialog, with the controls that show its progress.</summary>
    private sealed class Row
    {
        public required EmulatorUpdate Update { get; init; }
        public bool On = true;
        public required Border Box { get; init; }
        public required Control Tick { get; init; }
        public required TextBlock Name { get; init; }
        public required TextBlock Detail { get; init; }
        public required ProgressBar Bar { get; init; }
        public required TextBlock Status { get; init; }
        public bool Failed;
        public Border Holder { get; set; } = null!;
    }

    private readonly List<Row> _rows = [];
    private readonly Button _go;
    private readonly Button _later;
    private readonly HintBar _legend;
    private readonly TextBlock _title;
    private readonly TextBlock _summary;
    private readonly InputSource _device;
    private readonly Action _onClose;
    private readonly CancellationTokenSource _cts = new();
    private readonly TaskCompletionSource<bool> _choice = new();
    private readonly TaskCompletionSource _closed = new();
    private Mode _mode = Mode.Choose;
    private readonly ScrollViewer _scroll;
    private int _index;
    private bool _disposed;

    /// <summary>Completes with true when the player chooses to update (what is ticked is in <see cref="Selected"/>), false when they do not.</summary>
    public Task<bool> ChoiceTask => _choice.Task;

    /// <summary>Completes when the player closes the screen after the updates have finished.</summary>
    public Task Closed => _closed.Task;

    /// <summary>Stops the downloads (Back while they run).</summary>
    public CancellationToken Token => _cts.Token;

    public IReadOnlyList<EmulatorUpdate> Selected => _rows.Where(r => r.On).Select(r => r.Update).ToList();

    internal string StatusOf(EmulatorUpdate update) => _rows.First(r => r.Update == update).Status.Text ?? "";
    internal bool IsTicked(EmulatorUpdate update) => _rows.First(r => r.Update == update).On;
    internal string Summary => _summary.Text ?? "";

    public EmulatorUpdatesDialog(IReadOnlyList<EmulatorUpdate> updates, Action onClose, InputSource device)
    {
        _device = device;
        _onClose = onClose;
        StackPanel list = new();
        foreach (EmulatorUpdate update in updates)
        {
            Row row = BuildRow(update);
            _rows.Add(row);
            list.Children.Add(row.Holder);
        }

        _title = DialogUi.Text(updates.Count == 1 ? "An emulator update is available" : $"{updates.Count} emulator updates are available", 32);
        _summary = DialogUi.Text("Choose what to update. Each is downloaded and installed over the version you have; your settings and saves are kept.", 18, muted: true);
        _go = DialogUi.PlainButton("Update", () => Pick(true));
        _later = DialogUi.PlainButton("Not now", () => Pick(false));
        _go.PointerMoved += (_, _) => { if (_mode == Mode.Choose && _index != _rows.Count) { _index = _rows.Count; Highlight(); } };
        _later.PointerMoved += (_, _) => { if (_mode == Mode.Choose && _index != _rows.Count + 1) { _index = _rows.Count + 1; Highlight(); } };
        _legend = new HintBar { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };

        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Children = { _go, _later } };
        _scroll = new ScrollViewer
        {
            Content = list, MaxHeight = 460, Margin = new Thickness(0, 4, 0, 0),
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        Content = new Border
        {
            Background = Palette.Panel, CornerRadius = new CornerRadius(12), Padding = new Thickness(40, 32, 40, 28), MinWidth = 760, MaxWidth = 1000,
            Child = new StackPanel { Children = { _title, _summary, _scroll, buttons, _legend } },
        };
        Highlight();
        RenderLegend();
    }

    private Row BuildRow(EmulatorUpdate update)
    {
        Control tick = Icons.Make("check", 22, Brushes.Black, 3);
        Border box = new()
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2), BorderBrush = Palette.Muted,
            Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center, Child = tick,
        };
        TextBlock name = new() { Text = update.Name, FontSize = 24, Foreground = Palette.Fg, VerticalAlignment = VerticalAlignment.Center };
        TextBlock detail = new()
        {
            Text = update.Detail, FontSize = 16, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, TextAlignment = Avalonia.Media.TextAlignment.Right,
            Margin = new Thickness(24, 0, 0, 0),
        };
        ProgressBar bar = new() { Height = 10, Minimum = 0, Maximum = 1, IsIndeterminate = true, IsVisible = false, Foreground = Palette.Accent, Margin = new Thickness(0, 8, 0, 0) };
        TextBlock status = new() { FontSize = 15, Foreground = Palette.Muted, IsVisible = false, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };

        DockPanel top = new();
        DockPanel.SetDock(box, Dock.Left);
        DockPanel.SetDock(detail, Dock.Right);
        top.Children.Add(box);
        top.Children.Add(detail);
        top.Children.Add(name);

        Row row = new() { Update = update, Box = box, Tick = tick, Name = name, Detail = detail, Bar = bar, Status = status };
        Border holder = new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 12), Margin = new Thickness(0, 3), Background = Brushes.Transparent,
            Child = new StackPanel { Children = { top, bar, status } },
        }.Hand();
        row.Holder = holder;
        holder.PointerMoved += (_, _) => { int i = _rows.IndexOf(row); if (_mode == Mode.Choose && _index != i) { _index = i; Highlight(); } };
        holder.PointerReleased += (_, _) => { if (_mode == Mode.Choose) { _index = _rows.IndexOf(row); Toggle(row); } };
        return row;
    }

    private void Pick(bool go)
    {
        if (_mode != Mode.Choose) return;
        if (go && Selected.Count == 0) return;   // nothing ticked: nothing to update
        _choice.TrySetResult(go);
    }

    private void Toggle(Row row)
    {
        row.On = !row.On;
        Highlight();
    }

    private void Highlight()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            bool on = _mode == Mode.Choose && i == _index;
            row.Holder.Background = on ? Palette.Accent : Brushes.Transparent;
            row.Name.Foreground = on ? Brushes.Black : Palette.Fg;
            row.Detail.Foreground = on ? Brushes.Black : Palette.Muted;
            row.Box.Background = row.On ? (on ? Brushes.Black : Palette.Accent) : Brushes.Transparent;
            row.Box.BorderBrush = on ? Brushes.Black : Palette.Muted;
            row.Tick.IsVisible = row.On;
            ((Avalonia.Controls.Shapes.Path)row.Tick).Stroke = on ? Palette.Accent : Brushes.Black;
        }
        int count = Selected.Count;
        _go.Content = count == 0 ? "Update" : count == _rows.Count ? "Update all" : $"Update {count}";
        _go.IsEnabled = count > 0;
        DialogUi.Paint(_go, _index == _rows.Count ? Palette.Accent : Palette.PanelHi, _index == _rows.Count ? Brushes.Black : Palette.Fg);
        DialogUi.Paint(_later, _index == _rows.Count + 1 ? Palette.Accent : Palette.PanelHi, _index == _rows.Count + 1 ? Brushes.Black : Palette.Fg);
        if (_index < _rows.Count) _rows[_index].Holder.BringIntoView();
    }

    private void RenderLegend()
    {
        _legend.Render(_mode switch
        {
            Mode.Choose => [new("Move", Glyph.Move), new("Tick / choose", Glyph.Confirm), new("All / none", Glyph.Options), new("Not now", Glyph.Back)],
            Mode.Running => [new("Stop", Glyph.Back)],
            _ => [new("Close", Glyph.Confirm)],
        }, _device);
    }

    /// <summary>The player chose to update: the list turns into one progress line for each thing being updated.</summary>
    public void BeginRunning()
    {
        _mode = Mode.Running;
        IReadOnlyList<EmulatorUpdate> chosen = Selected;
        foreach (Row row in _rows)
        {
            if (!row.On) { row.Holder.IsVisible = false; continue; }
            row.Box.IsVisible = false;
            row.Bar.IsVisible = true;
            row.Status.IsVisible = true;
            row.Status.Text = "Waiting…";
            row.Holder.Background = Brushes.Transparent;
            row.Name.Foreground = Palette.Fg;
            row.Detail.Foreground = Palette.Muted;
        }
        _title.Text = chosen.Count == 1 ? "Updating an emulator" : $"Updating {chosen.Count} emulators";
        _summary.Text = "They download side by side. This takes a few minutes for the larger ones.";
        _go.IsVisible = false;
        _later.IsVisible = false;
        RenderLegend();
    }

    /// <summary>What one update is doing now (called from any thread).</summary>
    public void Report(EmulatorUpdate update, (string stage, double fraction) value) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_mode != Mode.Running || _rows.FirstOrDefault(r => r.Update == update) is not { } row) return;
            row.Status.Text = value.stage;
            row.Bar.IsIndeterminate = double.IsNaN(value.fraction);
            if (!double.IsNaN(value.fraction)) row.Bar.Value = Math.Clamp(value.fraction, 0, 1);
        });

    /// <summary>All the updates have finished (or were stopped): each line says how it went and the screen waits to be closed.</summary>
    public void Finish(IReadOnlyList<UpdateOutcome> outcomes, bool stopped)
    {
        _mode = Mode.Done;
        foreach (Row? row in _rows.Where(r => r.On))
        {
            row.Bar.IsVisible = false;
            UpdateOutcome? outcome = outcomes.FirstOrDefault(o => o.Update == row.Update);
            row.Failed = outcome?.Error is not null and not OperationCanceledException;
            row.Status.Text = outcome is null || outcome.Error is OperationCanceledException ? "Stopped" : outcome.Error is null ? "Updated" : "Couldn't update: " + outcome.Error.Message;
            row.Status.Foreground = row.Failed ? Palette.Hex("#F85149") : Palette.Muted;
        }
        int done = outcomes.Count(o => o.Error is null);
        int failed = outcomes.Count(o => o.Error is not null and not OperationCanceledException);
        _title.Text = failed == 0 && !stopped ? "Emulators updated" : stopped ? "Updating stopped" : "Some updates failed";
        _summary.Text = (done > 0 ? $"{done} updated. " : "") + (failed > 0 ? $"{failed} could not be updated; your existing version is still there. " : "") + (stopped ? "The rest were stopped." : "");
        RenderLegend();
    }

    /// <summary>Up and Down move the list a row at a time while no row is being chosen (while updating, and on the result), as a mouse wheel would.</summary>
    private void ScrollList(InputAction action)
    {
        int by = action == InputAction.Up ? -86 : action == InputAction.Down ? 86 : 0;
        if (by != 0) _scroll.Offset = new Vector(0, Math.Max(0, _scroll.Offset.Y + by));
    }

    public bool Handle(InputAction action)
    {
        switch (_mode)
        {
            case Mode.Choose:
                switch (action)
                {
                    case InputAction.Up: _index = Math.Max(0, _index - 1); Highlight(); break;
                    case InputAction.Down: _index = Math.Min(_rows.Count + 1, _index + 1); Highlight(); break;
                    case InputAction.Left when _index >= _rows.Count: _index = _rows.Count; Highlight(); break;
                    case InputAction.Right when _index >= _rows.Count: _index = _rows.Count + 1; Highlight(); break;
                    case InputAction.Accept:
                        if (_index < _rows.Count) Toggle(_rows[_index]);
                        else Pick(_index == _rows.Count);
                        break;
                    case InputAction.Options:
                        bool all = _rows.Any(r => !r.On);
                        foreach (Row r in _rows) r.On = all;
                        Highlight();
                        break;
                    case InputAction.Back: _choice.TrySetResult(false); break;
                }
                break;
            case Mode.Running:
                if (action == InputAction.Back) _cts.Cancel();
                else ScrollList(action);
                break;
            default:
                if (action is InputAction.Accept or InputAction.Back) _closed.TrySetResult();
                else ScrollList(action);
                break;
        }
        return true;   // modal: swallow everything
    }

    /// <summary>Idempotent: closes the screen.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _onClose();
        _cts.Dispose();
    }
}
