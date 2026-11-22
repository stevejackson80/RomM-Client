using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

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
        _bar = new ProgressBar { Height = 14, Minimum = 0, Maximum = 1, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 16), Foreground = Palette.Accent };
        StackPanel stack = new() { Width = 720 };
        stack.Children.Add(DialogUi.Text(title, 30));
        stack.Children.Add(_stage);
        stack.Children.Add(_bar);
        Button cancel = DialogUi.PlainButton("Cancel", () => _cts.Cancel());
        cancel.Margin = new Thickness(0);
        HintBar legend = new() { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        legend.Render([new("Cancel", Glyph.Back)], device);
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0), Children = { cancel, legend } });
        Content = DialogUi.Card(stack);
    }

    public void Report((string stage, double fraction) value) =>
        Dispatcher.UIThread.Post(() =>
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
