using RommClient.Contracts;
using RommFrontend.Core.Controllers;
using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Reports;
using RommFrontend.Desktop.Ui;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Services;

/// <summary>Where a problem happened, to put in an error report: the platform and emulator involved, if any.</summary>
internal sealed record ProblemInfo(string? Platform, string? Emulator, string? Details = null)
{
    /// <summary>The platform and emulator for a game.</summary>
    public static ProblemInfo For(AppServices services, RommRom rom)
    {
        var platform = services.Library.Current?.Platforms.FirstOrDefault(p => p.Id == rom.PlatformId);
        var req = platform is null ? null : services.Emulators.GetRequirement(platform.Slug, rom.Id);
        return new ProblemInfo(platform?.Title, req?.Emulator.Name);
    }
}

/// <summary>
/// The screens for sending feedback, a problem report or an error report. Each one shows the player exactly what will be sent
/// and sends it only when they choose Send; closing at any point sends nothing.
/// </summary>
internal sealed class ReportingFlow(AppServices services, MainWindow ui)
{
    private ReportService Reports => services.Reports;

    // ---------------------------------------------------------------- feedback

    public async Task FeedbackAsync()
    {
        var ratings = new List<MenuEntry>
        {
            new("status", "5 · Great", null),
            new("status", "4 · Good", null),
            new("status", "3 · Fine", null),
            new("status", "2 · Poor", null),
            new("status", "1 · Bad", null),
            new("back", "No rating", "Just send a message"),
        };
        var pick = await ui.ShowMenuAsync("How is RomM Client for you?", ratings,
            "Optional. What you say here helps decide what to improve. Nothing is sent until you have reviewed it.");
        if (pick < 0) return;
        int? rating = pick <= 4 ? 5 - pick : null;

        var message = await AskAsync("Your message");
        if (message is null) return;

        var (go, email) = await AskContactAsync();
        if (!go) return;

        var report = Reports.NewFeedback(rating, message, email);
        var choice = await ui.ShowNotesChoiceAsync("Send feedback?", "Review before sending", ReportPreview.For(report), ["Send", "Cancel"]);
        if (choice == 0) await SendAsync(ct => Reports.SendAsync(report, ct), "Thank you for the feedback.");
    }

    // ---------------------------------------------------------------- problem report

    public async Task ProblemAsync()
    {
        var title = await AskAsync("A short title for the problem");
        if (title is null) return;
        var description = await AskAsync("What happened? What did you expect?");
        if (description is null) return;

        string? steps = null;
        var addSteps = await ui.ChoiceAsync("Steps to repeat it", "If you know how to make the problem happen again, the steps help a lot.", 1, ["Add the steps", "Skip", "Cancel"]);
        if (addSteps is < 0 or 2) return;
        if (addSteps == 0) steps = await AskAsync("The steps, one after another");

        var recent = await ui.ChoiceAsync("Include what the app has been doing?",
            "This is a short list of recent events such as a game starting, a sync, or an error, kept in memory only. " +
            "It is not sent unless you choose to, and you see it before anything is sent.", 0, ["Include it", "Don't include it", "Cancel"]);
        if (recent is < 0 or 2) return;

        var (go, email) = await AskContactAsync();
        if (!go) return;

        var report = Reports.NewIssue(title, description, steps, attachActivity: recent == 0, email);
        var choice = await ui.ShowNotesChoiceAsync("Send problem report?", "Review before sending", ReportPreview.For(report), ["Send", "Cancel"]);
        if (choice == 0) await SendAsync(ct => Reports.SendAsync(report, ct), "Thank you for telling us.");
    }

    // ---------------------------------------------------------------- controller report (from the controller test)

    /// <summary>Sends what the controller test saw, with what the player says is wrong. They see everything that goes first.</summary>
    public async Task ControllerAsync(ControllerCapture capture, string description)
    {
        var (go, email) = await AskContactAsync();
        if (!go) return;
        var d = capture.Details;
        var report = Reports.NewControllerIssue(d.DisplayName, $"{d.VendorId:x4}:{d.ProductId:x4}", description, capture.ReportText(), email);
        var choice = await ui.ShowNotesChoiceAsync("Send controller report?", "Review before sending", ReportPreview.For(report, controller: true), ["Send", "Cancel"]);
        if (choice == 0) await SendAsync(ct => Reports.SendAsync(report, ct), "Thank you for the report.");
    }

    // ---------------------------------------------------------------- error report (from a failure dialog)

    public async Task ErrorAsync(string title, string message, ProblemInfo? info)
    {
        string? note = null;
        while (true)
        {
            var report = Reports.NewError(title, message, info?.Details, info?.Platform, info?.Emulator, note);
            var choice = await ui.ShowNotesChoiceAsync("Send error report?", "Review before sending", ReportPreview.For(report),
                ["Send", note is null ? "Add a note" : "Change the note", "Cancel"]);
            if (choice == 0) { await SendAsync(ct => Reports.SendAsync(report, ct), "Thank you for the report."); return; }
            if (choice != 1) return;
            note = await AskAsync("A note: what were you doing?", note ?? "") ?? note;
        }
    }

    // ---------------------------------------------------------------- shared steps

    /// <summary>Types some text with the on-screen keyboard (or the real one). Nothing typed means "never mind": null.</summary>
    private async Task<string?> AskAsync(string title, string initial = "")
    {
        var result = await ui.ShowKeyboardAsync(new KeyboardOptions { Title = title, Initial = initial });
        return string.IsNullOrWhiteSpace(result.Text) ? null : result.Text.Trim();
    }

    /// <returns>Whether to carry on, and the email address if the player gave one.</returns>
    private async Task<(bool Continue, string? Email)> AskContactAsync()
    {
        var pick = await ui.ChoiceAsync("Would you like a reply?",
            "You can add an email address so you can be answered. It is kept private: it is never shown publicly or put in the issue tracker.",
            1, ["Add an email address", "No thanks", "Cancel"]);
        if (pick is < 0 or 2) return (false, null);
        if (pick == 1) return (true, null);

        var email = await AskAsync("Your email address");
        if (email is null) return (true, null);
        if (!LooksLikeEmail(email))
        {
            await ui.ChoiceAsync("That doesn't look like an email address", "No email address will be added to the report.", "OK");
            return (true, null);
        }
        return (true, email);
    }

    internal static bool LooksLikeEmail(string text)
    {
        var at = text.IndexOf('@');
        return at > 0 && at == text.LastIndexOf('@') && !text.Any(char.IsWhiteSpace) && text.IndexOf('.', at) > at + 1 && !text.EndsWith('.');
    }

    /// <summary>Sends with a progress box; on a problem says why and offers to try again. Returns whether it was sent.</summary>
    private async Task<bool> SendAsync(Func<CancellationToken, Task<ReportResult>> send, string thanks)
    {
        while (true)
        {
            ReportResult result;
            using (var progress = ui.BeginProgress("Sending"))
            {
                try { result = await send(progress.Token); }
                catch (OperationCanceledException) { return false; }
            }

            if (result.Ok)
            {
                services.Activity.Add("Sent a report");
                var reference = result.Reference is { } id ? $"\n\nIf you write in about it, quote this reference:\n{id}" : "";
                await ui.ChoiceAsync("Sent", thanks + reference, "OK");
                return true;
            }
            var again = await ui.ChoiceAsync("The report wasn't sent", result.Problem ?? "Something went wrong.", 0, ["Try again", "Close"]);
            if (again != 0) return false;
        }
    }
}
