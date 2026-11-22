using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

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
        StackPanel stack = new();
        stack.Children.Add(DialogUi.Text(title, 34));
        stack.Children.Add(DialogUi.Text(message, 20, muted: true));
        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        _buttons = options.Select((o, i) =>
        {
            Button b = DialogUi.PlainButton(o, () => _tcs.TrySetResult(i));
            b.PointerMoved += (_, _) => { if (_index != i) { _index = i; Highlight(); } };   // see MenuPanel: real movement only
            row.Children.Add(b);
            return b;
        }).ToArray();
        stack.Children.Add(row);
        HintBar legend = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        legend.Render(options.Length == 1
            ? [new("Continue", Glyph.Confirm)]
            : [new("Choose", Glyph.Move), new("Select", Glyph.Confirm), new("Close", Glyph.Back)], device);
        stack.Children.Add(legend);
        Content = DialogUi.Card(stack);
        Highlight();
    }

    private void Highlight()
    {
        for (int i = 0; i < _buttons.Length; i++)
            DialogUi.Paint(_buttons[i], i == _index ? Palette.Accent : Palette.PanelHi, i == _index ? Brushes.Black : Palette.Fg);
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
        return true;   // modal: swallow everything
    }
}
