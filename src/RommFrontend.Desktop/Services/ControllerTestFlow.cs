using RommFrontend.Core;
using RommFrontend.Core.Controllers;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Services;

/// <summary>
/// The controller test from the main menu: choose a device, go through every button, stick and trigger, say what the problem is, and
/// (if the player wants) send it all as a report. Nothing is sent unless they choose Send, and they see everything first.
/// </summary>
internal sealed class ControllerTestFlow(AppServices services, MainWindow ui, IJoystickSource source)
{
    public async Task RunAsync()
    {
        IReadOnlyList<JoystickEntry> joysticks = source.Joysticks();
        if (joysticks.Count == 0)
        {
            await ui.ChoiceAsync("No controller found", "Connect a controller and try again. If it is connected and not listed, it may not be recognised by this computer at all.", "OK");
            return;
        }

        JoystickEntry? entry = await ChooseAsync(joysticks);
        if (entry is null) return;

        string description = "";
        ControllerCapture? capture = null;
        while (true)
        {
            capture ??= await ui.ShowControllerTestAsync(source, entry);
            if (capture is null) return;

            bool reporting = services.Reports.IsAvailable;
            List<MenuEntry> items = new()
            {
                new("flag", "Describe the problem", description.Length == 0 ? "Not written yet" : Summary(description)),
                new("status", "Send a report", reporting ? "You see what is sent first" : "Reporting isn't set up in this copy"),
                new("play", "Test again", $"{capture.ExpectedSeen} of {capture.ControlsExpected} controls seen"),
            };
            if (joysticks.Count > 1) items.Add(new("platforms", "Choose another controller", ControllerDb.DisplayName(entry.Name, entry.Guid)));
            items.Add(new("back", "Close", null));
            int pick = await ui.ShowMenuAsync("Controller test", items,
                $"{capture.Details.DisplayName} · UID {capture.Details.Guid}");
            if (pick is < 0 || pick == items.Count - 1) return;

            switch (pick)
            {
                case 0:
                    description = await DescribeAsync(description);
                    break;
                case 1:
                    if (!reporting)
                    {
                        await ui.ChoiceAsync("Reporting isn't set up", "This copy of the app doesn't know where to send reports.", "OK");
                        break;
                    }
                    if (description.Length == 0)
                    {
                        description = await DescribeAsync(description);
                        if (description.Length == 0) break;
                    }
                    await new ReportingFlow(services, ui).ControllerAsync(capture, description);
                    break;
                case 2:
                    capture = null;
                    break;
                case 3 when joysticks.Count > 1:
                    entry = await ChooseAsync(joysticks) ?? entry;
                    capture = null;
                    break;
            }
        }
    }

    /// <summary>Which device to test: the one in use first. With only one there is nothing to choose.</summary>
    private async Task<JoystickEntry?> ChooseAsync(IReadOnlyList<JoystickEntry> joysticks)
    {
        List<JoystickEntry> ordered = joysticks.OrderByDescending(j => j.Guid == source.ActiveGuid).ThenBy(j => !j.IsGamepad).ThenBy(j => j.Index).ToList();
        if (ordered.Count == 1) return ordered[0];
        List<MenuEntry> items = ordered.Select(j => new MenuEntry("platforms", ControllerDb.DisplayName(j.Name, j.Guid), $"{j.VendorId:x4}:{j.ProductId:x4}" + (j.IsGamepad ? "" : " · not a gamepad to SDL"))).ToList();
        int pick = await ui.ShowMenuAsync("Which controller?", items, "The one you are using is first.");
        return pick < 0 ? null : ordered[pick];
    }

    private async Task<string> DescribeAsync(string current)
    {
        KeyboardResult result = await ui.ShowKeyboardAsync(new KeyboardOptions { Title = "What is wrong with this controller?", Initial = current });
        return string.IsNullOrWhiteSpace(result.Text) ? current : result.Text.Trim();
    }

    private static string Summary(string text) => text.Length <= 60 ? text : text[..59] + "…";
}
