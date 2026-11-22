using RommClient.Contracts;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Reports;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Services;

/// <summary>
/// Reporting a problem, step by step: what it is about (and which emulator), a short title, how to make it happen again, an optional
/// email address, then everything that would be sent, shown in full, and sent only if the player says so. Back goes to the step before;
/// backing out of the first step, or choosing Cancel, ends it with nothing sent.
/// </summary>
internal sealed partial class ReportingFlow
{
    /// <summary>Where a step of the report wizard sends the player next.</summary>
    private enum Nav { Next, Back, Cancel, Sent }

    /// <summary>The steps of the report wizard.</summary>
    private enum Stage { Area, Summary, Steps, Reply, Review }

    /// <summary>What the player has said so far.</summary>
    private sealed class Draft
    {
        public ReportArea? Area;
        public string? EmulatorName;
        public EmulatorDefinition? Emulator;
        public string? Platform;
        public string Title = "";
        public string Steps = "";
        public string? Email;

        /// <summary>When the report starts from an error: what the app showed.</summary>
        public string? Error;

        /// <summary>The area is already known (an error), so that step is left out.</summary>
        public bool AreaKnown;
    }

    // ---------------------------------------------------------------- the two ways in

    /// <summary>"Report a problem" on the main menu: every step.</summary>
    public Task ProblemAsync() => WizardAsync(new Draft());

    /// <summary>"Send error report" on a failure: the same steps, with the area, platform, emulator, title and what the app showed filled in.</summary>
    public Task ErrorAsync(string title, string message, ProblemInfo? info)
    {
        EmulatorDefinition? emulator = info?.Emulator is { Length: > 0 } label ? EmulatorList.Find(label)?.Emulator : null;
        Draft draft = new()
        {
            AreaKnown = true,
            Area = info?.Emulator is { Length: > 0 } ? ReportAreas.Emulator : ReportAreas.Other,
            Emulator = emulator,
            EmulatorName = info?.Emulator,
            Platform = info?.Platform,
            Title = title.Length <= ReportLimits.BriefTitle ? title : title[..(ReportLimits.BriefTitle - 1)] + "…",
            Error = string.Join("\n\n", new[] { title, message, info?.Details }.Where(s => !string.IsNullOrWhiteSpace(s))),
        };
        return WizardAsync(draft);
    }

    // ---------------------------------------------------------------- the steps

    private async Task WizardAsync(Draft d)
    {
        Stage[] stages = d.AreaKnown
            ? new[] { Stage.Summary, Stage.Steps, Stage.Reply, Stage.Review }
            : new[] { Stage.Area, Stage.Summary, Stage.Steps, Stage.Reply, Stage.Review };
        for (int i = 0; i >= 0 && i < stages.Length;)
        {
            (int n, int total) = (i + 1, stages.Length);
            Nav nav = stages[i] switch
            {
                Stage.Area => await AreaStageAsync(d, n, total),
                Stage.Summary => await SummaryStageAsync(d, n, total),
                Stage.Steps => await StepsStageAsync(d, n, total),
                Stage.Reply => await ReplyStageAsync(d, n, total),
                _ => await ReviewStageAsync(d, n, total),
            };
            if (nav is Nav.Cancel or Nav.Sent) return;
            i += nav == Nav.Next ? 1 : -1;   // Back from the first step leaves
        }
    }

    private static string StepTitle(int n, int total, string what) => $"Step {n} of {total} · {what}";

    // 1: the area, and for an emulator which one
    private async Task<Nav> AreaStageAsync(Draft d, int n, int total)
    {
        while (true)
        {
            List<MenuEntry> items = ReportAreas.All.Select(a => new MenuEntry("status", a.Title, a.Hint)).ToList();
            int pick = await ui.ShowMenuAsync(StepTitle(n, total, "What is the problem about?"), items, "Back closes this without sending anything.");
            if (pick < 0) return Nav.Back;
            d.Area = ReportAreas.All[pick];
            if (!d.Area.NeedsEmulator) { d.Emulator = null; d.EmulatorName = null; return Nav.Next; }
            if (await EmulatorChoiceAsync(d, n, total)) return Nav.Next;
        }
    }

    /// <summary>1a: which emulator. False when the player went back to the areas.</summary>
    private async Task<bool> EmulatorChoiceAsync(Draft d, int n, int total)
    {
        IReadOnlyList<EmulatorListing> all = EmulatorList.All;
        List<MenuEntry> items = all.Select(e => new MenuEntry("platforms", e.Label)).Append(new MenuEntry("platforms", "Not sure, or another one")).ToList();
        int pick = await ui.ShowMenuAsync(StepTitle(n, total, "Which emulator?"), items, "Its log is added to the report if there is one. You see everything before it is sent.");
        if (pick < 0) return false;
        d.Emulator = pick < all.Count ? all[pick].Emulator : null;
        d.EmulatorName = pick < all.Count ? all[pick].Label : null;
        return true;
    }

    // 2: a short title
    private async Task<Nav> SummaryStageAsync(Draft d, int n, int total)
    {
        while (true)
        {
            KeyboardResult result = await ui.ShowKeyboardAsync(new KeyboardOptions
            {
                Title = StepTitle(n, total, "Describe the problem briefly"),
                Subtitle = $"A short title, up to {ReportLimits.BriefTitle} characters.",
                Initial = d.Title, MaxLength = ReportLimits.BriefTitle, ShowCount = true,
            });
            if (result.Cancelled) return Nav.Back;
            if (!string.IsNullOrWhiteSpace(result.Text)) { d.Title = result.Text.Trim(); return Nav.Next; }
            await ui.ChoiceAsync("A short description is needed", "It becomes the title of the report. Press Back on the keyboard to go to the step before.", "OK");
        }
    }

    // 3: how to make it happen again, over several lines
    private async Task<Nav> StepsStageAsync(Draft d, int n, int total)
    {
        KeyboardResult result = await ui.ShowKeyboardAsync(new KeyboardOptions
        {
            Title = StepTitle(n, total, d.Error is null ? "How can it be made to happen again?" : "What were you doing when it happened?"),
            Subtitle = "One step on each line (use the New line key). This helps a lot, but you can leave it empty: press Done with nothing typed.",
            Initial = d.Steps, MaxLength = ReportLimits.Steps, Multiline = true,
        });
        if (result.Cancelled) return Nav.Back;
        d.Steps = result.Text.Trim();
        return Nav.Next;
    }

    // 4: an email address, only if they want a reply
    private async Task<Nav> ReplyStageAsync(Draft d, int n, int total)
    {
        while (true)
        {
            int pick = await ui.ChoiceAsync(StepTitle(n, total, "Would you like a reply?"),
                "You can add an email address so you can be answered. It is kept private: it is never shown publicly or put in the issue tracker." +
                (d.Email is null ? "" : $"\n\nAt the moment: {d.Email}"),
                d.Email is null ? 1 : 0, [d.Email is null ? "Add an email address" : "Change the email address", "No thanks", "Back"]);
            if (pick is < 0 or 2) return Nav.Back;
            if (pick == 1) { d.Email = null; return Nav.Next; }

            KeyboardResult result = await ui.ShowKeyboardAsync(new KeyboardOptions
            {
                Title = "Your email address", Subtitle = "Only used to reply to this report.", Initial = d.Email ?? "", MaxLength = ReportLimits.Contact,
            });
            if (result.Cancelled) continue;
            string email = result.Text.Trim();
            if (email.Length == 0) { d.Email = null; return Nav.Next; }
            if (!LooksLikeEmail(email))
            {
                await ui.ChoiceAsync("That doesn't look like an email address", "Check it and try again, or choose No thanks.", "OK");
                continue;
            }
            d.Email = email;
            return Nav.Next;
        }
    }

    // 5: gather the logs and controller details, show all of it, and send it only if they say so
    private async Task<Nav> ReviewStageAsync(Draft d, int n, int total)
    {
        GamepadInfo? pad = ui.ActivePad;
        string? installDir = d.Emulator is null ? null : services.Emulators.InstallDir(d.Emulator);
        IReadOnlyList<ReportSection> attachments;
        using (ui.BeginProgress("Gathering the logs and your controller's details"))
        {
                attachments = await Task.Run(() => ReportAttachments.Gather(services.Activity, services.EmulatorLogs, services.Settings, pad, d.Emulator, installDir, d.Error));
        }

        while (true)
        {
            IssueReport report = Reports.NewProblem(d.Area?.Title ?? ReportAreas.Other.Title, d.Platform, d.EmulatorName, d.Title, d.Steps, d.Email, attachments);
            int choice = await ui.ShowNotesChoiceAsync(StepTitle(n, total, "Send this report?"),
                "This is everything that will be sent. Nothing has been sent yet.", ReportPreview.For(report), ["Send", "Back", "Cancel"]);
            if (choice == 0)
            {
                if (await SendAsync(ct => Reports.SendAsync(report, ct), "Thank you for telling us.")) return Nav.Sent;
                continue;   // it was not sent: they can try again from here, go back, or cancel
            }
            return choice == 1 || choice < 0 ? Nav.Back : Nav.Cancel;
        }
    }
}
