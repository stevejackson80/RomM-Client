using RommClient.Contracts;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for report wizard core.</summary>
public sealed class ReportWizardCoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-wizard-" + Guid.NewGuid().ToString("N"));

    public ReportWizardCoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // ---- the reference

    [Fact]
    public void A_reference_is_eight_capitals_and_digits_in_two_groups_of_four()
    {
        for (int i = 0; i < 200; i++)
            Assert.Matches("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", ReportReference.New());
        Assert.Equal(200, Enumerable.Range(0, 200).Select(_ => ReportReference.New()).Distinct().Count());
    }

    [Fact]
    public void A_reference_can_be_worked_out_from_an_id_and_the_same_id_always_gives_the_same_one()
    {
        Guid id = Guid.NewGuid();
        Assert.Equal(ReportReference.FromId(id), ReportReference.FromId(id));
        Assert.Matches("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", ReportReference.FromId(id));
        Assert.Equal(ReportReference.FromId(id), new ReportReceipt(id, null).ReferenceText);
        Assert.Equal("K7QM-2XDF", new ReportReceipt(id, null, "K7QM-2XDF").ReferenceText);
    }

    [Fact]
    public void A_typed_reference_is_forgiven_for_case_and_the_dash_but_not_for_the_wrong_letters()
    {
        Assert.Equal("K7QM-2XDF", ReportReference.Parse("k7qm-2xdf"));
        Assert.Equal("K7QM-2XDF", ReportReference.Parse(" K7QM2XDF "));
        Assert.Null(ReportReference.Parse("K7QM-2XD"));
        Assert.Null(ReportReference.Parse("K7QM-2XD0"));   // 0 is never used
        Assert.Null(ReportReference.Parse(null));
    }

    // ---- the Nintendo names on the keyboard's keys

    [Fact]
    public void A_Nintendo_pads_buttons_are_named_as_printed_on_them()
    {
        Assert.Equal("B", ButtonLabels.Name(InputSource.Nintendo, Glyph.Confirm));
        Assert.Equal("X", ButtonLabels.Name(InputSource.Nintendo, Glyph.Options));
        Assert.Equal("Y", ButtonLabels.Name(InputSource.Nintendo, Glyph.Search));
        Assert.Equal("L", ButtonLabels.Name(InputSource.Nintendo, Glyph.PageLeft));
        Assert.Equal("+", ButtonLabels.Name(InputSource.Nintendo, Glyph.Menu));
        Assert.Equal("NB", ButtonLabels.Token(InputSource.Nintendo, Glyph.Confirm));   // the token is what draws the button
    }

    // ---- emulator logs

    [Fact]
    public void The_newest_log_files_of_an_emulator_are_found_and_their_ends_kept()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "User", "Logs"));
        string old = Path.Combine(_dir, "User", "Logs", "dolphin.log");
        string recent = Path.Combine(_dir, "emulog.txt");
        File.WriteAllText(old, "old line\n");
        File.WriteAllText(recent, string.Join('\n', Enumerable.Range(1, 400).Select(i => $"line {i}")));
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        File.WriteAllText(Path.Combine(_dir, "settings.ini"), "not a log");
        File.WriteAllText(Path.Combine(_dir, "ancient.log"), "very old");
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "ancient.log"), DateTime.UtcNow.AddDays(-60));

        IReadOnlyList<EmulatorLogs.LogFile> logs = EmulatorLogs.Find(_dir, files: 2, tailBytes: 200);
        Assert.Equal(["emulog.txt", Path.Combine("User", "Logs", "dolphin.log")], logs.Select(l => l.Name));
        Assert.EndsWith("line 400", logs[0].Text);
        Assert.True(logs[0].Text.Length <= 200);
        Assert.StartsWith("line ", logs[0].Text);                 // it starts on a whole line
        Assert.Empty(EmulatorLogs.Find(Path.Combine(_dir, "missing")));
    }

    [Fact]
    public void What_an_emulator_printed_last_time_is_kept_by_emulator()
    {
        EmulatorLogs logs = new();
        Assert.Equal("", logs.LastOutput("dolphin"));
        logs.Remember("dolphin", "  crashed here \n");
        logs.Remember("pcsx2", "");
        Assert.Equal("crashed here", logs.LastOutput("DOLPHIN"));
        Assert.Equal("", logs.LastOutput("pcsx2"));
    }

    // ---- what goes with a report

    private static AppSettings Settings() => new();

    [Fact]
    public void The_attachments_hold_the_controller_the_emulators_output_and_log_and_the_recent_activity()
    {
        ActivityLog activity = new();
        activity.Add("Starting a GameCube game in Dolphin");
        EmulatorLogs logs = new();
        logs.Remember("dolphin", "last words");
        Directory.CreateDirectory(Path.Combine(_dir, "Logs"));
        File.WriteAllText(Path.Combine(_dir, "Logs", "dolphin.log"), "log text");
        GamepadInfo pad = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, "0300fa67c82d00000631000014017801", "guid,*,a:b0,", 1);

        IReadOnlyList<ReportSection> sections = ReportAttachments.Gather(activity, logs, Settings(), pad, EmulatorCatalog.ById("dolphin"), _dir, "It closed at once");

        Assert.Equal(["What the app showed", "Controller", "Dolphin: what it printed when it last closed", $"Dolphin: log file {Path.Combine("Logs", "dolphin.log")}", "What the app has been doing recently"],
            sections.Select(s => s.Heading));
        string controller = sections.Single(s => s.Heading == "Controller").Text;
        Assert.Contains("Controller database: 8BitDo Ultimate (same GUID)", controller);
        Assert.Contains("UID (SDL GUID): 0300fa67c82d00000631000014017801", controller);
        Assert.Contains("USB vendor:product: 2dc8:3106", controller);
        Assert.Contains("buttons drawn as: Nintendo", controller);
    }

    [Fact]
    public void With_no_emulator_and_no_controller_only_what_there_is_is_attached()
    {
        IReadOnlyList<ReportSection> sections = ReportAttachments.Gather(new ActivityLog(), new EmulatorLogs(), Settings(), null);
        Assert.Equal("No controller was connected.", Assert.Single(sections).Text);
    }

    [Fact]
    public void A_problem_report_carries_the_area_emulator_title_steps_and_cleaned_sections_inside_the_limits()
    {
        AppSettings settings = new() { ReportsUrl = "https://reports.example.test", ServerUrl = "http://192.168.1.5:8080" };
        ReportService service = new(settings, new ActivityLog());
        List<ReportSection> sections = new()
        {
            new("Controller", "Name: Pad", 6000),
            new("Dolphin: log file a.log", "connecting to http://192.168.1.5:8080/api\n" + new string('x', 20_000), 5000),
            new("Empty", "   ", 100),
        };

        IssueReport report = service.NewProblem("An emulator", "GameCube", "Dolphin", "Game closes", "1. start\n2. wait", "me@example.com", sections);

        Assert.Equal(("An emulator", "Dolphin", "GameCube"), (report.Area, report.Emulator, report.Platform));
        Assert.Equal("Game closes", report.Title);
        Assert.Equal("1. start\n2. wait", report.StepsToReproduce);
        Assert.Equal("me@example.com", report.Contact);
        Assert.Equal("Problem area: An emulator · Dolphin · GameCube", report.Description);
        Assert.StartsWith("== Controller ==\nName: Pad", report.Details);
        Assert.DoesNotContain("192.168.1.5", report.Details);       // the server address is taken out
        Assert.DoesNotContain("Empty", report.Details);               // a blank section is left out
        Assert.True(report.Details!.Length <= ReportLimits.Details);
        Assert.True(sections.Sum(s => s.MaxChars) < ReportLimits.Details);
    }

    [Fact]
    public void The_attachment_budgets_fit_inside_the_details_limit_with_room_for_headings()
    {
        int most = ReportAttachments.ActivityChars + ReportAttachments.OutputChars + 2 * ReportAttachments.LogChars + ReportAttachments.ControllerChars + ReportAttachments.ErrorChars;
        Assert.True(most + 500 < ReportLimits.Details, $"{most} is too much");
    }

    [Fact]
    public void Every_area_is_named_and_only_the_emulator_area_asks_for_an_emulator()
    {
        Assert.Equal(ReportAreas.All.Count, ReportAreas.All.Select(a => a.Title).Distinct().Count());
        Assert.Equal(["An emulator"], ReportAreas.All.Where(a => a.NeedsEmulator).Select(a => a.Title));
        Assert.Contains(ReportAreas.Controller, ReportAreas.All);
        Assert.Contains(ReportAreas.Other, ReportAreas.All);
    }
}
