using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RommFrontend.Core;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>First-run (and "Server settings") screen: where the RomM server is and how to sign in.</summary>
public sealed class SetupView : UserControl, IView
{
    private readonly AppServices _svc;
    private readonly MainWindow _host;
    private readonly TextBlock _intro = Label("Enter your server details.", margin: new Thickness(0, 0, 0, 28));
    private readonly TextBox _urlBox = new() { Margin = new Thickness(0, 0, 0, 18), PlaceholderText = "http://romm.local:8080" };
    private readonly TextBox _userBox = new() { Margin = new Thickness(0, 0, 0, 18) };
    private readonly TextBox _secretBox = new() { Margin = new Thickness(0, 0, 0, 18), PasswordChar = '•' };
    private readonly TextBlock _userLabel = Label("Username");
    private readonly TextBlock _secretLabel = Label("Password");
    private readonly CheckBox _tokenCheck = new() { Content = "Use a RomM client API token instead of a password", Margin = new Thickness(0, 0, 0, 28), FontSize = 18, Foreground = Palette.Fg };
    private readonly Button _connectButton = new() { Content = "Connect", HorizontalAlignment = HorizontalAlignment.Left, Foreground = Palette.Fg };
    private readonly Control[] _order;
    private readonly bool _addAccount;

    public IReadOnlyList<Hint> Hints { get; } =
    [
        new("Move", Glyph.Move),
        new("Next field / select", Glyph.Confirm),
        new("Back", Glyph.Back),
    ];

    private static TextBlock Label(string text, Thickness? margin = null) =>
        new() { Text = text, FontSize = 16, Foreground = Palette.Muted, Margin = margin ?? new Thickness(0, 0, 0, 4) };

    /// <param name="addAccount">Adds another account (user or server) and switches to it, instead of changing the current sign-in.</param>
    public SetupView(AppServices svc, MainWindow host, bool addAccount = false)
    {
        _svc = svc;
        _host = host;
        _addAccount = addAccount;
        _order = [_urlBox, _userBox, _secretBox, _tokenCheck, _connectButton];

        _urlBox.Text = svc.Settings.ServerUrl;
        _userBox.Text = addAccount ? "" : svc.Settings.Username;   // another user, usually on the same server
        _tokenCheck.IsChecked = !addAccount && svc.Settings.SecretIsToken;
        _tokenCheck.IsCheckedChanged += (_, _) => OnTokenToggled();
        _connectButton.Click += async (_, _) => await ConnectAsync();
        OnTokenToggled();

        Content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Width = 760,
            Children =
            {
                new TextBlock { Text = addAccount ? "Add an account" : "Connect to RomM", FontSize = 48, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8), Foreground = Palette.Fg },
                _intro,
                Label("Server URL"), _urlBox,
                _userLabel, _userBox,
                _secretLabel, _secretBox,
                _tokenCheck, _connectButton,
            },
        };
    }

    public void OnDeviceChanged(InputSource device) =>
        _intro.Text = $"Enter your server details. Type in each field and press {ButtonLabels.Name(device, Glyph.Confirm)} to move to the next one.";

    public void OnShown() => Dispatcher.UIThread.Post(() => (string.IsNullOrEmpty(_urlBox.Text) ? (Control)_urlBox : _connectButton).Focus());

    private void OnTokenToggled()
    {
        bool token = _tokenCheck.IsChecked == true;
        _userBox.IsEnabled = !token;
        _userLabel.Opacity = token ? 0.4 : 1;
        _secretLabel.Text = token ? "API token" : "Password";
    }

    private async Task ConnectAsync()
    {
        bool token = _tokenCheck.IsChecked == true;
        if (string.IsNullOrWhiteSpace(_urlBox.Text) || string.IsNullOrEmpty(_secretBox.Text) ||
            (!token && string.IsNullOrWhiteSpace(_userBox.Text)))
        {
            await _host.ChoiceAsync("Missing details", "Please fill in every field.", "OK");
            return;
        }
        if (_addAccount) await _host.AddAccountAsync(_urlBox.Text!, (_userBox.Text ?? "").Trim(), _secretBox.Text!, token);
        else await _host.ConnectAsync(_urlBox.Text!, (_userBox.Text ?? "").Trim(), _secretBox.Text!, token);
    }

    private int CurrentIndex()
    {
        IInputElement? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return Array.IndexOf(_order, focused);
    }

    /// <summary>Moves focus to the next enabled control in the given direction (stays put at the ends).</summary>
    private void Step(int current, int dir)
    {
        for (int i = current + dir; i >= 0 && i < _order.Length; i += dir)
            if (_order[i].IsEnabled) { _order[i].Focus(); return; }
        if (current < 0) _order[0].Focus();
    }

    /// <summary>Controller: open the on-screen keyboard for the field, then carry on to the next one.</summary>
    private async Task EditFieldAsync(TextBox field)
    {
        int index = Array.IndexOf(_order, field);
        KeyboardResult result = await _host.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = field == _urlBox ? "Server URL" : field == _userBox ? "Username" : _secretLabel.Text ?? "",
            Initial = field.Text ?? "",
            Masked = field == _secretBox,
        });
        field.Text = result.Text;
        field.Focus();
        Step(index, +1);
    }

    public bool Handle(InputAction action)
    {
        int current = CurrentIndex();
        switch (action)
        {
            case InputAction.Up: Step(current, -1); return true;
            case InputAction.Down: Step(current, +1); return true;
            case InputAction.Accept:
                if (current >= 0 && _order[current] is Button b) b.Command?.Execute(null);
                if (current >= 0 && _order[current] is Button) _ = ConnectAsync();
                else if (current >= 0 && _order[current] is CheckBox c) c.IsChecked = c.IsChecked != true;
                else if (current >= 0 && _order[current] is TextBox field && _host.UsingController) _ = EditFieldAsync(field);
                else Step(current, +1);   // keyboard: Enter moves to the next field
                return true;
            case InputAction.Back:
                // First-run has nowhere to go back to; if already configured, return to the library.
                if (_svc.Settings.IsConfigured) _host.GoBack();
                return true;
        }
        return false;
    }
}
