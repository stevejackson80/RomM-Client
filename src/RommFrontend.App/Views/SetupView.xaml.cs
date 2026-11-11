using RommFrontend.Core;
using RommFrontend.Core.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RommFrontend.App.Input;
using RommFrontend.App.Services;

namespace RommFrontend.App.Views;

public partial class SetupView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly Control[] _order;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Select / on-screen keyboard", Glyph.Confirm),
        new("Back", Glyph.Back),
    ];

    public SetupView(AppServices svc, MainWindow host)
    {
        InitializeComponent();
        _svc = svc;
        _host = host;
        _order = [UrlBox, UserBox, SecretBox, TokenCheck, ConnectButton];
        UrlBox.Text = svc.Settings.ServerUrl;
        UserBox.Text = svc.Settings.Username;
        TokenCheck.IsChecked = svc.Settings.SecretIsToken;
        OnTokenToggled(null, null!);
    }

    public void OnDeviceChanged(InputSource device) =>
        Intro.Text = device == InputSource.KeyboardMouse
            ? $"Enter your server details. Type in each field and press {ButtonLabels.Name(device, Glyph.Confirm)} to move to the next one."
            : $"Enter your server details. Press {ButtonLabels.Name(device, Glyph.Confirm)} on a field to open the on-screen keyboard.";

    public void OnShown() => Dispatcher.BeginInvoke(() => Keyboard.Focus(string.IsNullOrEmpty(UrlBox.Text) ? UrlBox : ConnectButton));

    private void OnTokenToggled(object? sender, RoutedEventArgs e)
    {
        var token = TokenCheck.IsChecked == true;
        UserBox.IsEnabled = !token;
        UserLabel.Opacity = token ? 0.4 : 1;
        SecretLabel.Text = token ? "API token" : "Password";
    }

    private async void OnConnect(object sender, RoutedEventArgs e)
    {
        var token = TokenCheck.IsChecked == true;
        if (string.IsNullOrWhiteSpace(UrlBox.Text) || string.IsNullOrEmpty(SecretBox.Password) ||
            (!token && string.IsNullOrWhiteSpace(UserBox.Text)))
        {
            await _host.ChoiceAsync("Missing details", "Please fill in every field.", "OK");
            return;
        }
        await _host.ConnectAsync(UrlBox.Text, UserBox.Text.Trim(), SecretBox.Password, token);
    }

    public bool Handle(InputAction action)
    {
        var current = Array.IndexOf(_order, Keyboard.FocusedElement);
        switch (action)
        {
            case InputAction.Up:
                Step(current, -1);
                return true;
            case InputAction.Down:
                Step(current, +1);
                return true;
            case InputAction.Accept:
                switch (Keyboard.FocusedElement)
                {
                    case Button b: b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); break;
                    case CheckBox c: c.IsChecked = c.IsChecked != true; break;
                    case TextBox or PasswordBox: _ = EditFieldAsync((Control)Keyboard.FocusedElement); break;
                }
                return true;
            case InputAction.Back:
                // First-run has nowhere to go back to; if already configured, return to the library.
                if (_svc.Settings.IsConfigured) _host.GoBack();
                return true;
        }
        return false;
    }

    /// <summary>Moves focus to the next enabled control in the given direction (stays put at the ends).</summary>
    private void Step(int current, int dir)
    {
        for (var i = current + dir; i >= 0 && i < _order.Length; i += dir)
            if (_order[i].IsEnabled) { Keyboard.Focus(_order[i]); return; }
        if (current < 0) Keyboard.Focus(_order[0]);
    }

    /// <summary>Controller: open the on-screen keyboard for the field. Keyboard: Enter just moves to the next field.</summary>
    private async Task EditFieldAsync(Control field)
    {
        var index = Array.IndexOf(_order, field);
        if (!_host.UsingController) { Step(index, +1); return; }

        var masked = field is PasswordBox;
        var result = await _host.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = field == UrlBox ? "Server URL" : field == UserBox ? "Username" : SecretLabel.Text,
            Initial = field is PasswordBox p ? p.Password : ((TextBox)field).Text,
            Masked = masked,
        });

        if (field is PasswordBox pb) pb.Password = result.Text; else ((TextBox)field).Text = result.Text;
        Keyboard.Focus(field);
        Step(index, +1); // carry on to the next field
    }
}
