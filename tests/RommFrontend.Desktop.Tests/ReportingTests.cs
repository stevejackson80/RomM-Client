using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

public sealed class ReportingTests : IDisposable
{
    private sealed class Recording(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return answer(request);
        }
    }

    private const string Reference = "K7QM-2XDF";
    private static readonly Guid ReferenceId = Guid.Parse("12345678-1234-1234-1234-123456789abc");

    private static HttpResponseMessage Created() => new(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{ReferenceId}}","reference":"{{Reference}}"}""", Encoding.UTF8, "application/json") };

    private readonly ReportService _original = Fixture.Services.Reports;
    private readonly string _originalUrl = Fixture.Services.Settings.ReportsUrl;

    public void Dispose()
    {
        Fixture.Services.Reports = _original;
        Fixture.Services.Settings.ReportsUrl = _originalUrl;
    }

    /// <summary>A window with reporting set up (or not) and a stand-in for the service that remembers what it was sent.</summary>
    private static (MainWindow Window, Recording Service) Open(bool configured = true, Func<HttpRequestMessage, HttpResponseMessage>? answer = null)
    {
        var svc = Fixture.Services;
        svc.Settings.ReportsUrl = configured ? "http://localhost:5080" : ReportService.Off;
        var service = new Recording(answer ?? (_ => Created()));
        svc.Reports = new ReportService(svc.Settings, svc.Activity, null, new HttpClient(service));

        var window = new MainWindow(svc, new SoundtrackPlayer(svc, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return (window, service);
    }

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Lets work that finishes on another thread (sending) complete, up to a few seconds.</summary>
    private static void WaitFor(MainWindow w, string text)
    {
        for (var i = 0; i < 150 && !Texts(w).Contains(text); i++) { Thread.Sleep(20); Settle(); }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (var a in actions) { w.OnAction(a); Settle(); }
    }

    private static void Down(MainWindow w, int times) => Press(w, Enumerable.Repeat(InputAction.Down, times).ToArray());

    private static void TypeAndDone(MainWindow w, string text)
    {
        var keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    private static bool Shows(MainWindow w, string text) => Texts(w).Any(t => t.Contains(text));

    // ---- the menu

    [Fact]
    public void Without_an_address_the_menu_has_no_reporting_and_a_failure_has_only_ok() => Headless.Run(() =>
    {
        var (w, service) = Open(configured: false);
        _ = w.ShowMainMenuAsync();
        Settle();
        Assert.DoesNotContain("Send feedback", Texts(w));
        Assert.DoesNotContain("Report a problem", Texts(w));
        Press(w, InputAction.Back);

        _ = w.ShowProblemAsync("Couldn't download the game", "It did not work.");
        Settle();
        Assert.Contains("Couldn't download the game", Texts(w));
        Assert.DoesNotContain("Send error report", Texts(w));
        Assert.Empty(service.Requests);
    });

    [Fact]
    public void With_an_address_the_menu_offers_feedback_and_problem_reports() => Headless.Run(() =>
    {
        var (w, _) = Open();
        _ = w.ShowMainMenuAsync();
        Settle();
        Assert.Contains("Send feedback", Texts(w));
        Assert.Contains("Report a problem", Texts(w));
        Assert.Contains("Quit", Texts(w));
        Press(w, InputAction.Back);
        Assert.False(w.HasDialogOpen);
    });

    // ---- feedback

    private static void OpenFeedback(MainWindow w)
    {
        _ = w.ShowMainMenuAsync();
        Settle();
        Down(w, 9);   // (after the emulator updates and the Controller test)
        Press(w, InputAction.Accept);   // Send feedback
    }

    [Fact]
    public void Feedback_is_reviewed_and_sent_only_when_the_player_chooses_Send() => Headless.Run(() =>
    {
        var (w, service) = Open();
        OpenFeedback(w);
        Assert.Contains("How is RomM Client for you?", Texts(w));

        Press(w, InputAction.Accept);                  // 5 · Great
        TypeAndDone(w, "A lovely app.");
        Assert.Contains("Would you like a reply?", Texts(w));
        Press(w, InputAction.Accept);                  // No thanks (the highlighted answer)

        Assert.Contains("Send feedback?", Texts(w));   // the review
        Assert.Contains("A lovely app.", Texts(w));
        Assert.Contains("5 out of 5", Texts(w));
        Assert.Contains(Texts(w), t => t.Contains("Nothing is sent until you choose Send"));
        Assert.Empty(service.Requests);                // nothing has gone yet

        Press(w, InputAction.Accept);                  // Send
        WaitFor(w, "Sent");

        var request = Assert.Single(service.Requests);
        Assert.Equal("http://localhost:5080/api/reports/feedback", request.Url);
        Assert.Contains("A lovely app.", request.Body);
        Assert.Contains("Sent", Texts(w));
        Assert.True(Shows(w, Reference), "the reference is shown");
    });

    [Fact]
    public void Cancelling_at_the_review_sends_nothing() => Headless.Run(() =>
    {
        var (w, service) = Open();
        OpenFeedback(w);
        Press(w, InputAction.Accept);
        TypeAndDone(w, "Never mind.");
        Press(w, InputAction.Accept);                  // no reply wanted
        Assert.Contains("Send feedback?", Texts(w));

        Press(w, InputAction.Back);                    // close the review
        Settle();
        Assert.False(w.HasDialogOpen);
        Assert.Empty(service.Requests);
    });

    [Fact]
    public void Typing_nothing_ends_the_flow_without_sending() => Headless.Run(() =>
    {
        var (w, service) = Open();
        OpenFeedback(w);
        Press(w, InputAction.Accept);
        Press(w, InputAction.Menu);                    // the keyboard closed with nothing typed
        Assert.False(w.HasDialogOpen);
        Assert.Empty(service.Requests);
    });

    // ---- a problem report and an error report are in ReportWizardTests

    [Fact]
    public void Closing_a_failure_with_OK_sends_nothing_and_is_remembered_for_a_later_report() => Headless.Run(() =>
    {
        var (w, service) = Open();
        _ = w.ShowProblemAsync("Update failed", "It did not work.");
        Settle();
        Press(w, InputAction.Accept);                     // OK, the first answer
        Assert.False(w.HasDialogOpen);
        Assert.Empty(service.Requests);
        Assert.Contains(Fixture.Services.Activity.Recent(), l => l.Contains("Update failed: It did not work."));
    });
}
