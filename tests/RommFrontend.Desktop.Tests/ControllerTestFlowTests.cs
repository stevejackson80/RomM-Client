using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Desktop.Input;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>The controller test from the main menu, through to a report being sent.</summary>
public sealed class ControllerTestFlowTests : IDisposable
{
    /// <summary>A web handler that answers from a function and keeps every request it was sent.</summary>
    private sealed class Recording : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{Guid.NewGuid()}}"}""", Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>A pad reader that returns what the test sets instead of reading a real pad.</summary>
    private sealed class FakeReader(PadDetails details) : IJoystickReader
    {
        public PadDetails Details => details;
        public PadSnapshot Read() => new(new HashSet<PadControl>(), new short[6], [false, false], [0, 0], [0]);
        public void Dispose() { }
    }

    /// <summary>A list of attached joysticks set by the test.</summary>
    private sealed class FakeSource(params JoystickEntry[] joysticks) : IJoystickSource
    {
        public bool Navigation = true;
        public IReadOnlyList<JoystickEntry> Joysticks() => joysticks;
        public IJoystickReader? Open(JoystickEntry joystick) => new FakeReader(new PadDetails(joystick.Name, joystick.Guid, joystick.VendorId, joystick.ProductId, 0x114, joystick.IsGamepad, "Xbox One", joystick.Index, 2, 2, 1, "", "SDL 3.4.0"));
        public bool NavigationEnabled { set => Navigation = value; }
        public string? ActiveGuid => joysticks.FirstOrDefault()?.Guid;
    }

    private static readonly JoystickEntry EightBitDo = new(5, 1, "XInput Controller", "0300fa67c82d00000631000014017801", 0x2DC8, 0x3106, true);
    private static readonly JoystickEntry Ps4 = new(1, 0, "PS4 Controller", "03008fe54c050000c405000000016800", 0x054C, 0x05C4, true);

    private readonly ReportService _original = Fixture.Services.Reports;
    private readonly string _originalUrl = Fixture.Services.Settings.ReportsUrl;

    public void Dispose()
    {
        Fixture.Services.Reports = _original;
        Fixture.Services.Settings.ReportsUrl = _originalUrl;
    }

    private static (MainWindow Window, Recording Service) Open(bool configured = true)
    {
        AppServices svc = Fixture.Services;
        svc.Settings.ReportsUrl = configured ? "http://localhost:5080" : ReportService.Off;
        Recording service = new();
        svc.Reports = new ReportService(svc.Settings, svc.Activity, null, new HttpClient(service));
        MainWindow window = new(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return (window, service);
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
    }

    private static void WaitFor(MainWindow w, string text)
    {
        for (int i = 0; i < 150 && !Texts(w).Contains(text); i++) { Thread.Sleep(20); Settle(); }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static void TypeAndDone(MainWindow w, string text)
    {
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    [Fact]
    public void The_main_menu_has_a_controller_test_whether_or_not_reporting_is_set_up() => Headless.Run(() =>
    {
        (MainWindow? w, Recording _) = Open(configured: false);
        w.ShowTab(MainWindow.EmulatorsTab);
        Settle();
        Assert.Contains("Controller test", Texts(w));
    });

    [Fact]
    public void With_no_controller_it_says_so() => Headless.Run(() =>
    {
        (MainWindow? w, Recording _) = Open();
        _ = new ControllerTestFlow(Fixture.Services, w, new FakeSource()).RunAsync();
        Settle();
        Assert.Contains("No controller found", Texts(w));
    });

    [Fact]
    public void One_controller_goes_straight_to_the_test_and_controller_presses_are_not_commands_while_it_is_open() => Headless.Run(() =>
    {
        (MainWindow? w, Recording _) = Open();
        FakeSource source = new(EightBitDo);
        _ = new ControllerTestFlow(Fixture.Services, w, source).RunAsync();
        Settle();
        Assert.Contains("Controller test", Texts(w));
        Assert.Contains("0300fa67c82d00000631000014017801", string.Join(' ', Texts(w)));
        Assert.False(source.Navigation);

        Press(w, InputAction.Accept);                                  // Enter on the keyboard finishes it
        Assert.True(source.Navigation);                                // and the pad is a pad again
        Assert.Contains("Describe the problem", Texts(w));
        Assert.Contains("Not written yet", Texts(w));
    });

    [Fact]
    public void Several_controllers_are_listed_with_the_one_in_use_first() => Headless.Run(() =>
    {
        (MainWindow? w, Recording _) = Open();
        _ = new ControllerTestFlow(Fixture.Services, w, new FakeSource(EightBitDo, Ps4)).RunAsync();
        Settle();
        Assert.Contains("Which controller?", Texts(w));
        List<string> names = Texts(w).Where(t => t.StartsWith("8BitDo") || t.StartsWith("PS4 Controller")).ToList();
        Assert.Equal(["8BitDo Ultimate", "PS4 Controller"], names);
        Press(w, InputAction.Accept);
        Assert.Contains("Controller test", Texts(w));
    });

    [Fact]
    public void A_report_with_a_description_is_reviewed_and_sent_with_the_devices_uid_and_name() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open();
        _ = new ControllerTestFlow(Fixture.Services, w, new FakeSource(EightBitDo)).RunAsync();
        Settle();
        Press(w, InputAction.Accept);                                  // finish the test
        Press(w, InputAction.Down, InputAction.Accept);                // "Send a report", with nothing described yet: it asks first
        Assert.Contains("What is wrong with this controller?", Texts(w));
        TypeAndDone(w, "The right stick is stuck.");

        Assert.Contains("Would you like a reply?", Texts(w));
        Press(w, InputAction.Accept);                                  // No thanks
        Assert.Contains("Send controller report?", Texts(w));          // the review
        Assert.Contains("The right stick is stuck.", Texts(w));
        Assert.Contains(Texts(w), t => t.Contains("UID (SDL GUID): 0300fa67c82d00000631000014017801"));
        Assert.Empty(service.Requests);                                // nothing has gone yet

        Press(w, InputAction.Accept);                                  // Send
        WaitFor(w, "Sent");

        (string Url, string Body) request = Assert.Single(service.Requests);
        Assert.Equal("http://localhost:5080/api/reports/issues", request.Url);
        Assert.Contains("The right stick is stuck.", request.Body);
        Assert.Contains("0300fa67c82d00000631000014017801", request.Body);
        Assert.Contains("XInput Controller", request.Body);
    });

    [Fact]
    public void Without_reporting_the_test_can_still_be_run_and_says_why_it_cannot_be_sent() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open(configured: false);
        _ = new ControllerTestFlow(Fixture.Services, w, new FakeSource(EightBitDo)).RunAsync();
        Settle();
        Press(w, InputAction.Accept);
        Assert.Contains("Reporting isn't set up in this copy", Texts(w));
        Press(w, InputAction.Down, InputAction.Accept);
        Assert.Contains("Reporting isn't set up", Texts(w));
        Assert.Empty(service.Requests);
    });
}
