using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Reports;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Reporting a problem, step by step, from the main menu or from a failure.</summary>
public sealed class ReportWizardTests : IDisposable
{
    /// <summary>A web handler that answers from a function and keeps every request it was sent.</summary>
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

    private static HttpResponseMessage Created() =>
        new(HttpStatusCode.Created) { Content = new StringContent($$"""{"id":"{{Guid.NewGuid()}}","reference":"{{Reference}}"}""", Encoding.UTF8, "application/json") };

    private readonly ReportService _original = Fixture.Services.Reports;
    private readonly string _originalUrl = Fixture.Services.Settings.ReportsUrl;

    public void Dispose()
    {
        Fixture.Services.Reports = _original;
        Fixture.Services.Settings.ReportsUrl = _originalUrl;
    }

    private static (MainWindow Window, Recording Service) Open(Func<HttpRequestMessage, HttpResponseMessage>? answer = null)
    {
        AppServices svc = Fixture.Services;
        svc.Settings.ReportsUrl = "http://localhost:5080";
        Recording service = new(answer ?? (_ => Created()));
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
        for (int i = 0; i < 200 && !Texts(w).Any(t => t.Contains(text)); i++) { Thread.Sleep(20); Settle(); }
    }

    private static List<string> Texts(Avalonia.Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static bool Shows(MainWindow w, string text) => Texts(w).Any(t => t.Contains(text));

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static void TypeAndDone(MainWindow w, string text)
    {
        // The keyboard opens a moment after the step is chosen, and on a busy CI machine that moment can be long.
        ContentControl host = w.FindControl<ContentControl>("DialogHost")!;
        for (int i = 0; i < 200 && host.Content is not OnScreenKeyboard; i++) { Thread.Sleep(20); Settle(); }
        OnScreenKeyboard keyboard = (OnScreenKeyboard)host.Content!;
        keyboard.TypeText(text);
        Press(w, InputAction.Menu);
    }

    private static void StartFromMenu(MainWindow w)
    {
        w.ShowTab(MainWindow.AboutTab);
        Settle();
        Press(w, Enumerable.Repeat(InputAction.Down, 2).ToArray());    // after Check for updates and Send feedback
        Press(w, InputAction.Accept);                                  // Report a problem
    }

    private static void Pick(MainWindow w, int row)
    {
        Press(w, Enumerable.Repeat(InputAction.Down, row).Append(InputAction.Accept).ToArray());
    }

    [Fact]
    public void The_steps_run_in_order_and_nothing_is_sent_until_the_player_says_so() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open();
        StartFromMenu(w);
        Assert.True(Shows(w, "Step 1 of 5 · What is the problem about?"));
        Assert.Contains("Controller or input", Texts(w));
        Pick(w, 1);                                                    // Controller or input

        Assert.True(Shows(w, "Step 2 of 5 · Describe the problem briefly"));
        TypeAndDone(w, "Right stick is stuck");
        Assert.True(Shows(w, "Step 3 of 5"));
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText("Plug the pad in\nPush the right stick");     // several lines
        Press(w, InputAction.Menu);
        Assert.True(Shows(w, "Step 4 of 5 · Would you like a reply?"));
        Press(w, InputAction.Accept);                                  // No thanks

        WaitFor(w, "Step 5 of 5");
        Assert.True(Shows(w, "Step 5 of 5 · Send this report?"));
        List<string> texts = Texts(w);
        Assert.Contains("Controller or input", texts);
        Assert.Contains(texts, t => t.Contains("Right stick is stuck"));
        Assert.Contains(texts, t => t.Contains("Plug the pad in") && t.Contains("Push the right stick"));
        Assert.Contains(texts, t => t.Contains("== Controller =="));
        Assert.Empty(service.Requests);

        Press(w, InputAction.Accept);                                  // Send
        WaitFor(w, Reference);
        (string Url, string Body) request = Assert.Single(service.Requests);
        Assert.Equal("http://localhost:5080/api/reports/issues", request.Url);
        Assert.Contains("Right stick is stuck", request.Body);
        Assert.Contains("\"area\":\"Controller or input\"", request.Body);
        Assert.Contains("Plug the pad in\\nPush the right stick", request.Body);
        Assert.True(Shows(w, Reference), "the short reference is shown");
    });

    [Fact]
    public void An_emulator_problem_asks_which_one_and_attaches_its_log_file() => Headless.Run(() =>
    {
        AppServices svc = Fixture.Services;
        EmulatorDefinition dolphin = EmulatorCatalog.ById("dolphin")!;
        string logs = Path.Combine(svc.Emulators.InstallDir(dolphin), "User", "Logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "dolphin.log"), "CORE: starting\nVIDEO: something went wrong\n");
        try
        {
            (MainWindow? w, Recording? service) = Open();
            StartFromMenu(w);
            Pick(w, 0);                                                // An emulator
            Assert.True(Shows(w, "Step 1 of 5 · Which emulator?"));
            Pick(w, EmulatorList.All.ToList().FindIndex(e => e.Emulator.Id == "dolphin"));

            TypeAndDone(w, "Game closes");
            Press(w, InputAction.Menu);                                // no steps
            Press(w, InputAction.Accept);                              // no reply
            WaitFor(w, "Step 5 of 5");
            Assert.Contains(Texts(w), t => t.Contains("Dolphin: log file") && t.Contains("dolphin.log"));
            Assert.Contains(Texts(w), t => t.Contains("VIDEO: something went wrong"));

            Press(w, InputAction.Accept);
            WaitFor(w, Reference);
            string body = Assert.Single(service.Requests).Body;
            Assert.Contains("\"emulator\":\"Dolphin\"", body);
            Assert.Contains("something went wrong", body);
        }
        finally { Directory.Delete(svc.Emulators.InstallDir(dolphin), recursive: true); }
    });

    [Fact]
    public void Back_goes_to_the_step_before_and_backing_out_of_the_first_step_sends_nothing() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open();
        StartFromMenu(w);
        Pick(w, 8);                                                    // Something else
        Assert.True(Shows(w, "Step 2 of 5"));
        Press(w, InputAction.Back);                                    // the keyboard backs out: to the areas again
        Assert.True(Shows(w, "Step 1 of 5 · What is the problem about?"));
        Press(w, InputAction.Back);                                    // out of the first step
        Settle();
        Assert.False(w.HasDialogOpen);
        Assert.Empty(service.Requests);
    });

    [Fact]
    public void The_title_is_needed_and_is_limited_to_sixty_characters() => Headless.Run(() =>
    {
        (MainWindow? w, Recording _) = Open();
        StartFromMenu(w);
        Pick(w, 8);
        Press(w, InputAction.Menu);                                    // Done with nothing typed
        Assert.Contains("A short description is needed", Texts(w));
        Press(w, InputAction.Accept);                                  // OK: the keyboard is back
        OnScreenKeyboard keyboard = (OnScreenKeyboard)w.FindControl<ContentControl>("DialogHost")!.Content!;
        keyboard.TypeText(new string('x', 100));
        Assert.Equal(60, keyboard.Text.Length);
        Assert.Contains("60 / 60", Texts(w));
        Press(w, InputAction.Back);
    });

    [Fact]
    public void An_email_that_is_not_one_is_refused_and_a_good_one_goes_in_the_report_but_is_shown_as_private() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open();
        StartFromMenu(w);
        Pick(w, 8);
        TypeAndDone(w, "Odd thing");
        Press(w, InputAction.Menu);
        Press(w, InputAction.Up, InputAction.Accept);                  // Add an email address
        TypeAndDone(w, "not-an-email");
        Assert.Contains("That doesn't look like an email address", Texts(w));
        Press(w, InputAction.Accept);                                  // OK
        Press(w, InputAction.Up, InputAction.Accept);
        TypeAndDone(w, "me@example.com");

        WaitFor(w, "Step 5 of 5");
        Assert.Contains(Texts(w), t => t.Contains("me@example.com"));
        Assert.Contains(Texts(w), t => t.Contains("kept private"));
        Press(w, InputAction.Accept);
        WaitFor(w, Reference);
        Assert.Contains("me@example.com", Assert.Single(service.Requests).Body);
    });

    [Fact]
    public void A_failure_starts_the_same_steps_with_the_area_title_and_what_the_app_showed_filled_in() => Headless.Run(() =>
    {
        (MainWindow? w, Recording? service) = Open();
        _ = w.ShowProblemAsync("Couldn't download the game", "Could not reach http://127.0.0.1:9 for the game.", new ProblemInfo("PlayStation 3", "RPCS3"));
        Settle();
        Press(w, InputAction.Down, InputAction.Accept);                // Send error report

        Assert.True(Shows(w, "Step 1 of 4 · Describe the problem briefly"));   // no area step: it is known
        Press(w, InputAction.Menu);                                    // keep the title
        Assert.True(Shows(w, "Step 2 of 4 · What were you doing when it happened?"));
        Press(w, InputAction.Menu);
        Press(w, InputAction.Accept);                                  // no reply

        WaitFor(w, "Step 4 of 4");
        List<string> texts = Texts(w);
        Assert.Contains(texts, t => t.Contains("Could not reach [server] for the game."));   // the server address is gone
        Assert.DoesNotContain(texts, t => t.Contains("127.0.0.1"));
        Assert.Contains("PlayStation 3", texts);
        Assert.Contains("RPCS3", texts);
        Assert.Empty(service.Requests);

        Press(w, InputAction.Accept);
        WaitFor(w, Reference);
        (string Url, string Body) request = Assert.Single(service.Requests);
        Assert.Equal("http://localhost:5080/api/reports/issues", request.Url);
        Assert.DoesNotContain("127.0.0.1", request.Body);
        Assert.Contains("download the game", request.Body);   // (the apostrophe is escaped in JSON)
    });

    [Fact]
    public void A_picture_of_the_keyboard_steps()
    {
        if (Environment.GetEnvironmentVariable("ROMM_CONTROLLER_SCREENSHOT") is not { Length: > 0 } dir) return;
        Headless.Run(() =>
        {
            Directory.CreateDirectory(dir);
            foreach ((string? name, KeyboardOptions? options) in new[]
            {
                ("wizard-summary", new KeyboardOptions { Title = "Step 2 of 5 · Describe the problem briefly", Subtitle = "A short title, up to 60 characters.", Initial = "Right stick is stuck", MaxLength = 60, ShowCount = true }),
                ("wizard-steps", new KeyboardOptions { Title = "Step 3 of 5 · How can it be made to happen again?", Subtitle = "One step on each line (use the New line key). This helps a lot, but you can leave it empty: press Done with nothing typed.", Initial = "Plug the pad in\nPush the right stick", MaxLength = 4000, Multiline = true }),
            })
            {
                OnScreenKeyboard keyboard = new(options, InputSource.Nintendo);
                Window window = new() { Width = 1000, Height = 800, Content = new Grid { Background = Avalonia.Media.Brushes.Black, Children = { keyboard } } };
                window.Show();
                for (int i = 0; i < 4; i++) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
#pragma warning disable CS0618
                window.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
                window.Close();
            }
        });
    }

    [Fact]
    public void When_sending_fails_the_player_is_told_why_and_can_try_again() => Headless.Run(() =>
    {
        int calls = 0;
        (MainWindow? w, Recording? service) = Open(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : Created());
        _ = w.ShowProblemAsync("Sync failed", "It did not work.");
        Settle();
        Press(w, InputAction.Down, InputAction.Accept);
        Press(w, InputAction.Menu);
        Press(w, InputAction.Menu);
        Press(w, InputAction.Accept);
        WaitFor(w, "Step 4 of 4");
        Press(w, InputAction.Accept);                                  // Send
        WaitFor(w, "The report wasn't sent");
        Assert.Contains(Texts(w), t => t.Contains("a few reports just now"));

        Press(w, InputAction.Accept);                                  // Try again
        WaitFor(w, Reference);
        Assert.Equal(2, service.Requests.Count);
    });
}
