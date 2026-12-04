using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Input;
using RommFrontend.Core.Updates;
using RommFrontend.Desktop.Views;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for update flow.</summary>
public sealed class UpdateFlowTests
{
    private static readonly UpdateInfo Newer = new("9.9.9", "RomM Client v9.9.9", "## What's new\n- A shiny thing", new DateTimeOffset(2026, 11, 13, 10, 0, 0, TimeSpan.Zero),
        true, "RommClient-Setup-9.9.9.exe", "https://example.test/x.exe", 16 * 1024 * 1024, "https://example.test/SHA256SUMS.txt");

    private static MainWindow Open()
    {
        MainWindow window = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Settle();
        return window;
    }

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    private static void Press(MainWindow w, params InputAction[] actions)
    {
        foreach (InputAction a in actions) { w.OnAction(a); Settle(); }
    }

    private static Core.Storage.AppSettings Settings => Fixture.Services.Settings;

    private static void Reset() { Settings.IgnoredUpdateVersion = ""; Settings.UpdateRemindAfter = null; }

    [Fact]
    public void The_menu_has_a_check_for_updates_entry_showing_the_version() => Headless.Run(() =>
    {
        MainWindow w = Open();
        w.ShowTab(MainWindow.AboutTab);
        Settle();
        List<string> texts = Texts(w);
        Assert.Contains("Check for updates", texts);
        Assert.Contains("Version " + UpdateService.CurrentVersion, texts);
        Assert.Contains("Quit", texts);
    });

    [Fact]
    public void A_new_version_is_shown_with_its_details_and_the_three_choices() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();

        List<string> texts = Texts(w);
        Assert.Contains("Update available", texts);
        string message = string.Join("\n", texts);
        Assert.Contains("Version 9.9.9 is available", message);
        Assert.Contains($"you have {UpdateService.CurrentVersion}", message);
        Assert.Contains("A shiny thing", message);
        Assert.Contains("16 MB", message);
        Assert.Contains("Download and install", texts);
        Assert.Contains("Remind me later", texts);
        Assert.Contains("Ignore this version", texts);
        Reset();
    });

    [Fact]
    public void Ignoring_a_version_means_the_start_up_check_stays_quiet_about_it() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Right, InputAction.Right, InputAction.Accept);   // "Ignore this version"
        Assert.Equal("9.9.9", Settings.IgnoredUpdateVersion);
        Assert.DoesNotContain("Update available", Texts(w));

        _ = flow.CheckAsync(askedByUser: false);                              // the next start-up
        Settle();
        Assert.DoesNotContain("Update available", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);                               // the menu still shows it
        Settle();
        Assert.Contains("Update available", Texts(w));
        Reset();
    });

    [Fact]
    public void Remind_me_later_waits_at_least_six_hours() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer));
        DateTimeOffset before = DateTimeOffset.Now;
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Right, InputAction.Accept);                      // "Remind me later"

        Assert.True(Settings.UpdateRemindAfter >= before + TimeSpan.FromHours(6));
        Assert.Equal("", Settings.IgnoredUpdateVersion);
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("Update available", Texts(w));
        Reset();
    });

    [Fact]
    public void Download_and_install_starts_the_install() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateInfo? installed = null;
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), u => { installed = u; return Task.CompletedTask; });
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Press(w, InputAction.Accept);
        Assert.Equal("9.9.9", installed?.Version);
        Reset();
    });

    [Fact]
    public void A_download_the_server_refuses_is_explained_without_the_raw_error() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        using (HttpClient http = new(new NotFoundHandler()))
        {
            UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), download: http);
            _ = flow.CheckAsync(askedByUser: false);
            Settle();
            Press(w, InputAction.Accept);   // "Download and install"

            string message = string.Join("\n", Texts(w));
            Assert.Contains("Update failed", message);
            Assert.Contains("The update couldn't be downloaded.", message);
            Assert.DoesNotContain("404", message);
        }
        Reset();
    });

    [Theory]
    [InlineData("dropped")]   // the connection goes part-way through
    [InlineData("timeout")]   // looks like a cancel, but the player did not press it
    [InlineData("denied")]    // the downloads folder cannot be written
    public void A_download_that_fails_part_way_is_explained_without_the_raw_error(string how) => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        Exception failure = how switch
        {
            "dropped" => new IOException($"raw error text ({how})"),
            "timeout" => new TaskCanceledException($"raw error text ({how})"),
            _ => new UnauthorizedAccessException($"raw error text ({how})"),
        };
        using (HttpClient http = new(new FailingDownloadHandler(failure)))
        {
            UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), download: http);
            _ = flow.CheckAsync(askedByUser: false);
            Settle();
            Press(w, InputAction.Accept);   // "Download and install"
            Settle();

            string message = string.Join("\n", Texts(w));
            Assert.Contains("Update failed", message);
            Assert.Contains("The update couldn't be downloaded.", message);
            Assert.DoesNotContain("raw error text", message);
            // The cause is still there for an error report, which attaches what the app has been doing. The log is shared by every
            // test, so each case looks for its own words.
            Assert.Contains(Fixture.Services.Activity.Recent(), line => line.Contains($"Update download: {failure.GetType().Name}: raw error text ({how})"));
        }
        Reset();
    });

    [Fact]
    public void An_update_that_cannot_be_installed_is_explained_without_the_raw_error() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        byte[] installer = System.Text.Encoding.UTF8.GetBytes("the update");
        string sums = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(installer)) + "  RommClient-Setup-9.9.9.exe\n";
        using (HttpClient http = new(new GoodDownloadHandler(installer, sums)))
        {
            UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), download: http,
                apply: _ => throw new System.ComponentModel.Win32Exception("raw install text"));
            _ = flow.CheckAsync(askedByUser: false);
            Settle();
            Press(w, InputAction.Accept);   // "Download and install"
            for (int tries = 0; tries < 200 && !Texts(w).Contains("Update failed"); tries++)
            {
                Thread.Sleep(10);
                Settle();
            }

            string message = string.Join("\n", Texts(w));
            Assert.Contains("The update couldn't be installed.", message);
            Assert.Contains("RommClient-Setup-9.9.9.exe", message);   // where the download was kept
            Assert.DoesNotContain("raw install text", message);
            Assert.Contains(Fixture.Services.Activity.Recent(), line => line.Contains("Update install: Win32Exception: raw install text"));
        }
        Reset();
    });

    /// <summary>A web handler that gives an installer and checksums that match it.</summary>
    private sealed class GoodDownloadHandler(byte[] installer, string sums) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = request.RequestUri!.AbsolutePath.EndsWith("SHA256SUMS.txt") ? new StringContent(sums) : new ByteArrayContent(installer),
            });
    }

    [Theory]
    [InlineData(false)]   // the cancel arrives as a cancel
    [InlineData(true)]    // or as the connection being torn down
    public void Cancelling_the_download_says_nothing(bool asBrokenConnection) => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        using (HttpClient http = new(new WaitingHandler(asBrokenConnection)))
        {
            UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(Newer), download: http);
            _ = flow.CheckAsync(askedByUser: false);
            Settle();
            Press(w, InputAction.Accept);   // "Download and install"
            Assert.Contains("Downloading version 9.9.9", Texts(w));

            Press(w, InputAction.Back);
            // The request ends on another thread; wait for the window to hear of it.
            for (int tries = 0; tries < 200 && Texts(w).Contains("Downloading version 9.9.9"); tries++)
            {
                Thread.Sleep(10);
                Settle();
            }
            Assert.DoesNotContain("Update failed", Texts(w));
            Assert.DoesNotContain("Downloading version 9.9.9", Texts(w));
        }
        Reset();
    });

    /// <summary>A web handler that never answers, until the request is cancelled.</summary>
    private sealed class WaitingHandler(bool asBrokenConnection) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try { await Task.Delay(Timeout.Infinite, cancellationToken); }
            catch (OperationCanceledException) when (asBrokenConnection) { throw new IOException("torn down"); }
            throw new InvalidOperationException("The wait only ends by being cancelled.");
        }
    }

    /// <summary>A web handler that gives the checksums, then fails while the installer is being read.</summary>
    private sealed class FailingDownloadHandler(Exception failure) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = request.RequestUri!.AbsolutePath.EndsWith("SHA256SUMS.txt")
                    ? new StringContent("abc123  RommClient-Setup-9.9.9.exe\n")
                    : new StreamContent(new FailingStream(failure)),
            });
    }

    /// <summary>A stream whose every read fails with the given error.</summary>
    private sealed class FailingStream(Exception failure) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw failure;
        public override int Read(Span<byte> buffer) => throw failure;
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => Task.FromException<int>(failure);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => ValueTask.FromException<int>(failure);
    }

    /// <summary>A web handler that says nothing is there.</summary>
    private sealed class NotFoundHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }

    [Fact]
    public void Asking_when_there_is_nothing_new_says_so_but_the_start_up_check_does_not() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(null));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("You're up to date", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);
        Settle();
        Assert.Contains("You're up to date", Texts(w));
    });

    [Fact]
    public void A_failed_check_is_reported_only_when_the_player_asked() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        UpdateFlow flow = new(Fixture.Services, w, _ => throw new HttpRequestException("offline"));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("Couldn't check for updates", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);
        Settle();
        Assert.Contains("Couldn't check for updates", Texts(w));
    });

    [Fact]
    public void A_rate_limited_check_says_so_and_when_to_try_again_only_when_the_player_asked() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(7);
        UpdateFlow flow = new(Fixture.Services, w, _ => throw new UpdateRateLimitedException(at));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        Assert.DoesNotContain("Couldn't check for updates", Texts(w));

        _ = flow.CheckAsync(askedByUser: true);
        Settle();
        List<string> texts = Texts(w);
        Assert.Contains("Couldn't check for updates", texts);
        Assert.Contains(texts, t => t.Contains("GitHub is limiting how often update checks can be made from your network") && t.Contains($"after {at.ToLocalTime():HH:mm}"));
        Assert.DoesNotContain(texts, t => t.Contains("could not be reached"));   // it is not a connection problem
    });

    [Fact]
    public void The_rate_limit_message_without_a_reset_time_still_makes_sense()
    {
        string text = UpdateFlow.RateLimitMessage(null);
        Assert.Contains("GitHub is limiting", text);
        Assert.Contains("try again in a little while", text);
    }

    private static List<NoteBlock> LongNotes() =>
    [
        new(NoteKind.Heading, "What's new in v9.9.9"),
        new(NoteKind.Subheading, "Choose the emulator"),
        new(NoteKind.Paragraph, "An introduction before the list."),
        .. Enumerable.Range(1, 40).Select(i => new NoteBlock(NoteKind.Bullet, $"Point number {i}, which is long enough to be worth reading in full and not cut off at the edge of the box.")),
        new(NoteKind.Paragraph, "A closing line after the list."),
        new(NoteKind.Heading, "Installing"),
    ];

    private static NotesChoiceDialog OpenNotes(MainWindow w, out Task<int> result)
    {
        Task<int> task = w.ShowNotesChoiceAsync("Update available", "Version 9.9.9 is available.", LongNotes(), ["Download and install", "Remind me later", "Ignore this version"]);
        Settle();
        result = task;
        return w.GetVisualDescendants().OfType<NotesChoiceDialog>().Single();
    }

    [Fact]
    public void Long_notes_sit_in_a_scrollable_area_and_every_line_of_them_can_be_reached() => Headless.Run(() =>
    {
        MainWindow w = Open();
        NotesChoiceDialog dialog = OpenNotes(w, out Task<int>? result);
        ScrollViewer scroller = dialog.Scroller;

        Assert.True(scroller.Extent.Height > scroller.Viewport.Height, "the notes are longer than the area, so it scrolls");
        Assert.True(scroller.Viewport.Height <= w.Bounds.Height, "and the dialog fits on screen");
        Assert.Equal(0, scroller.Offset.Y);
        Assert.Contains("Point number 1, which", string.Join("\n", Texts(w)));

        w.OnAction(InputAction.Down); Settle();
        double one = scroller.Offset.Y;
        Assert.True(one > 0);                                                   // Down scrolls the notes
        w.OnAction(InputAction.PageRight); Settle();
        Assert.True(scroller.Offset.Y > one + scroller.Viewport.Height * 0.5);  // a page at a time
        w.OnAction(InputAction.Up); Settle();
        Assert.True(scroller.Offset.Y < one + scroller.Viewport.Height);

        for (int i = 0; i < 100; i++) w.OnAction(InputAction.PageRight);
        Settle();
        Assert.Equal(scroller.Extent.Height - scroller.Viewport.Height, scroller.Offset.Y, 1);   // all the way to the end, and no further
        Assert.False(result.IsCompleted);                                       // scrolling never answers the question

        for (int i = 0; i < 100; i++) w.OnAction(InputAction.PageLeft);
        Settle();
        Assert.Equal(0, scroller.Offset.Y);
        w.OnAction(InputAction.Back); Settle();
    });

    [Fact]
    public void Left_and_right_choose_a_button_accept_answers_and_back_closes() => Headless.Run(() =>
    {
        MainWindow w = Open();
        OpenNotes(w, out Task<int>? first);
        w.OnAction(InputAction.Accept); Settle();
        Assert.Equal(0, first.Result);                                          // starts on "Download and install"

        OpenNotes(w, out Task<int>? second);
        w.OnAction(InputAction.Right); w.OnAction(InputAction.Right); w.OnAction(InputAction.Accept); Settle();
        Assert.Equal(2, second.Result);                                         // "Ignore this version"

        OpenNotes(w, out Task<int>? third);
        w.OnAction(InputAction.Right); w.OnAction(InputAction.Left); w.OnAction(InputAction.Down); w.OnAction(InputAction.Back); Settle();
        Assert.Equal(-1, third.Result);
        Assert.False(w.HasDialogOpen);
    });

    [Fact]
    public void A_list_has_space_above_and_below_it_and_headings_have_air_above_them() => Headless.Run(() =>
    {
        MainWindow w = Open();
        NotesChoiceDialog dialog = OpenNotes(w, out _);
        StackPanel panel = (StackPanel)dialog.Scroller.Content!;
        List<Control> children = panel.Children.ToList();
        double Top(Control c) => c.Margin.Top;

        Assert.Equal(0, Top(children[0]));                                      // nothing above the first line
        Assert.True(Top(children[1]) >= 16);                                    // the subheading
        double paragraph = Top(children[2]);
        double firstBullet = Top(children[3]);
        double nextBullet = Top(children[4]);
        double afterList = Top(children[^2]);
        double finalHeading = Top(children[^1]);
        Assert.True(firstBullet > nextBullet, "more space above the first bullet than between bullets");
        Assert.True(firstBullet > paragraph, "a list is set off from the line before it");
        Assert.True(afterList > nextBullet, "and from the line after it");
        Assert.True(finalHeading >= 20);
        w.OnAction(InputAction.Back); Settle();
    });

    [Fact]
    public void The_update_question_shows_every_block_of_the_notes_not_a_summary() => Headless.Run(() =>
    {
        Reset();
        MainWindow w = Open();
        string notes = string.Join("\n", Enumerable.Range(1, 30).Select(i => "- Item " + i)) + "\n\n### Last heading";
        UpdateInfo info = Newer with { Notes = notes };
        UpdateFlow flow = new(Fixture.Services, w, _ => Task.FromResult<UpdateInfo?>(info));
        _ = flow.CheckAsync(askedByUser: false);
        Settle();
        string all = string.Join("\n", Texts(w));
        Assert.Contains("Item 30", all);                                       // beyond the old 12-line cut-off
        Assert.Contains("Last heading", all);
        Assert.DoesNotContain("\u2026", all);                                 // no "…" where text was dropped
        w.OnAction(InputAction.Back); Settle();
        Reset();
    });
}
