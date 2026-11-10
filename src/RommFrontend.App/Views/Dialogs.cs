using RommFrontend.Core.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RommFrontend.App.Input;

namespace RommFrontend.App.Views;

internal static class DialogUi
{
    public static Border Card(UIElement content) => new()
    {
        Background = (Brush)Application.Current.FindResource("Panel"),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(40, 32, 40, 32),
        MinWidth = 640,
        MaxWidth = 960,
        Child = content,
    };

    public static TextBlock Text(string s, double size, bool muted = false) => new()
    {
        Text = s,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 16),
        Foreground = (Brush)Application.Current.FindResource(muted ? "Muted" : "Fg"),
    };
}

/// <summary>Modal message with a row of buttons. Completes with the chosen index, or -1 when dismissed with Back.</summary>
public sealed class ChoiceDialog : ContentControl, IInputHandler
{
    private readonly Button[] _buttons;
    private readonly TaskCompletionSource<int> _tcs = new();
    private int _index;

    public Task<int> Result => _tcs.Task;

    public ChoiceDialog(string title, string message, string[] options, InputSource device, int defaultIndex = 0)
    {
        _index = Math.Clamp(defaultIndex, 0, options.Length - 1);
        var stack = new StackPanel();
        stack.Children.Add(DialogUi.Text(title, 34));
        stack.Children.Add(DialogUi.Text(message, 20, muted: true));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        _buttons = options.Select((o, i) =>
        {
            var b = new Button { Content = o, Margin = new Thickness(12, 0, 0, 0), Focusable = false };
            b.Click += (_, _) => _tcs.TrySetResult(i);
            b.MouseEnter += (_, _) => { _index = i; Highlight(); };
            row.Children.Add(b);
            return b;
        }).ToArray();
        stack.Children.Add(row);
        // Same button icons as the footer legend (Xbox / PlayStation glyphs or keycaps), not plain text.
        var legend = new HintBar { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        legend.Render(options.Length == 1
            ? [new("Continue", Glyph.Confirm)]
            : [new("Choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);
        stack.Children.Add(legend);
        Content = DialogUi.Card(stack);
        Highlight();
    }

    private void Highlight()
    {
        for (var i = 0; i < _buttons.Length; i++)
            _buttons[i].Background = (Brush)Application.Current.FindResource(i == _index ? "Accent" : "PanelHi");
    }

    public bool Handle(InputAction action)
    {
        switch (action)
        {
            case InputAction.Left or InputAction.Up: _index = Math.Max(0, _index - 1); Highlight(); break;
            case InputAction.Right or InputAction.Down: _index = Math.Min(_buttons.Length - 1, _index + 1); Highlight(); break;
            case InputAction.Accept: _tcs.TrySetResult(_index); break;
            case InputAction.Back: _tcs.TrySetResult(_buttons.Length == 1 ? 0 : -1); break;
        }
        return true; // modal: swallow everything
    }
}

/// <summary>Progress dialog doubling as an <see cref="IProgress{T}"/> and cancellation source. Dispose to close it.</summary>
public sealed class ProgressDialog : ContentControl, IInputHandler, IProgress<(string stage, double fraction)>, IDisposable
{
    private readonly TextBlock _stage;
    private readonly ProgressBar _bar;
    private readonly CancellationTokenSource _cts = new();
    private readonly Action _onClose;

    public CancellationToken Token => _cts.Token;

    public ProgressDialog(string title, Action onClose, InputSource device)
    {
        _onClose = onClose;
        _stage = DialogUi.Text("Starting…", 20, muted: true);
        _bar = new ProgressBar { Height = 14, Minimum = 0, Maximum = 1, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 16) };
        var stack = new StackPanel { Width = 720 };
        stack.Children.Add(DialogUi.Text(title, 30));
        stack.Children.Add(_stage);
        stack.Children.Add(_bar);
        var cancel = new Button { Content = "Cancel", Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        cancel.Click += (_, _) => _cts.Cancel();
        var legend = new HintBar { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        legend.Render([new("Cancel", Glyph.Back)], device);
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { cancel, legend } });
        Content = DialogUi.Card(stack);
    }

    public void Report((string stage, double fraction) value) =>
        Dispatcher.InvokeAsync(() =>
        {
            _stage.Text = value.stage;
            _bar.IsIndeterminate = double.IsNaN(value.fraction);
            if (!double.IsNaN(value.fraction)) _bar.Value = Math.Clamp(value.fraction, 0, 1);
        });

    public bool Handle(InputAction action)
    {
        if (action == InputAction.Back) _cts.Cancel();
        return true;
    }

    private bool _disposed;

    /// <summary>Idempotent: callers may dispose explicitly and again via <c>using</c>.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _onClose();
        _cts.Dispose();
    }
}
