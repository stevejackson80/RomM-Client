using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for soundtrack.</summary>
public sealed class SoundtrackTests
{
    private static RommRom Rom101 => Fixture.Services.Library.Current!.Roms.Single(r => r.Id == 101);

    /// <summary>Lets the UI thread run (the player reports back through it) until the condition holds.</summary>
    private static bool WaitFor(Func<bool> condition, int milliseconds = 5000)
    {
        DateTime until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            if (condition()) return true;
            Thread.Sleep(15);
        }
        return condition();
    }

    private static (SoundtrackPlayer player, FakeAudioOutput output) NewPlayer()
    {
        FakeAudioOutput output = new();
        return (new SoundtrackPlayer(Fixture.Services, () => output), output);
    }

    [Fact]
    public void A_saved_soundtrack_plays_to_the_end_and_reports_its_progress() => Headless.Run(() =>
    {
        (SoundtrackPlayer? player, FakeAudioOutput? output) = NewPlayer();
        int changes = 0;
        player.Changed += () => changes++;

        player.Play(Rom101);
        Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));
        Assert.Equal("From cache", player.Source);
        Assert.InRange(player.Duration.TotalSeconds, 0.9, 1.1);
        Assert.Equal(22050, output.Rate);
        Assert.Equal(0.85f, output.LastVolume);

        Assert.True(WaitFor(() => player.State == SoundtrackState.Stopped, 8000));    // a one second track
        Assert.InRange(output.Written, 21000, 23000);                                  // all of it was sent
        Assert.Null(player.Error);
        Assert.True(changes >= 3);
    });

    [Fact]
    public void Pausing_stops_the_sound_and_resuming_carries_on() => Headless.Run(() =>
    {
        (SoundtrackPlayer? player, FakeAudioOutput? output) = NewPlayer();
        player.Play(Rom101);
        Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));

        player.TogglePause();
        Assert.Equal(SoundtrackState.Paused, player.State);
        WaitFor(() => false, 150);                                                     // let the player thread notice
        long atPause = output.Written;
        WaitFor(() => false, 400);
        Assert.Equal(atPause, output.Written);                                         // nothing more was sent while paused

        player.TogglePause();
        Assert.Equal(SoundtrackState.Playing, player.State);
        Assert.True(WaitFor(() => player.State == SoundtrackState.Stopped, 8000));
        Assert.InRange(output.Written, 21000, 23000);
    });

    [Fact]
    public void Stopping_ends_playback_at_once() => Headless.Run(() =>
    {
        (SoundtrackPlayer? player, FakeAudioOutput _) = NewPlayer();
        player.Play(Rom101);
        Assert.True(WaitFor(() => player.State == SoundtrackState.Playing));
        player.Stop();
        Assert.Equal(SoundtrackState.Stopped, player.State);
        Assert.False(player.IsFor(Rom101));
        Assert.Equal("", player.Source);
    });

    [Fact]
    public void A_format_that_cannot_be_decoded_yet_says_what_is_supported() => Headless.Run(() =>
    {
        (SoundtrackPlayer? player, FakeAudioOutput _) = NewPlayer();
        RommRom rom = new()
        {
            Id = 999, Name = "Flac only",
            Files = [new RommRomFile { Id = 1, FileName = "01 Theme.flac", Category = "soundtrack" }],
        };
        player.Play(rom);

        Assert.Equal(SoundtrackState.Stopped, player.State);
        Assert.Contains("MP3", player.Error);
    });

    [Fact]
    public void Without_a_sound_device_the_player_reports_it_instead_of_failing_silently() => Headless.Run(() =>
    {
        SoundtrackPlayer player = new(Fixture.Services, () => new NoDevice());
        player.Play(Rom101);
        Assert.True(WaitFor(() => player.Error != null));
        Assert.Contains("sound device", player.Error);
        Assert.Equal(SoundtrackState.Stopped, player.State);
    });

    /// <summary>An audio output that reports there is no sound device.</summary>
    private sealed class NoDevice : RommFrontend.Desktop.Input.IAudioOutput
    {
        public bool Open(int sampleRate, int channels, out string? error) { error = "No sound device is available."; return false; }
        public void Write(ReadOnlySpan<float> samples) { }
        public int QueuedSamples => 0;
        public void Pause() { }
        public void Resume() { }
        public void Clear() { }
        public float Volume { set { } }
        public void Dispose() { }
    }

    // ---------------------------------------------------------------- in the app

    private static MainWindow OpenGames(out FakeAudioOutput output)
    {
        FakeAudioOutput fake = output = new FakeAudioOutput();
        MainWindow window = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => fake)) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(1);
        window.OnAction(InputAction.Right);    // Sega Genesis comes after Nintendo's two platforms
        window.OnAction(InputAction.Right);
        window.OnAction(InputAction.Accept);   // open it; Altered Beast (with the soundtrack) is first in the list
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<string> Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").Where(t => t.Length > 0).ToList();

    [Fact]
    public void A_game_with_a_soundtrack_shows_its_card_and_the_soundtrack_button_plays_it() => Headless.Run(() =>
    {
        MainWindow w = OpenGames(out _);
        Assert.Contains("tone", Texts(w));                       // the card is titled after the single track
        Assert.Contains(Texts(w), t => t.StartsWith("43 KB"));

        w.OnAction(InputAction.Soundtrack);
        Assert.True(WaitFor(() => w.Soundtrack.State == SoundtrackState.Playing));
        Assert.True(w.Soundtrack.IsFor(Rom101));
        Assert.True(WaitFor(() => Texts(w).Any(t => t.Contains("Altered Beast") && t.Contains("0:0"))));   // the footer shows what is playing

        w.OnAction(InputAction.Soundtrack);                      // pause
        Assert.Equal(SoundtrackState.Paused, w.Soundtrack.State);
        w.Soundtrack.Stop();
    });

    [Fact]
    public void Autoplay_starts_the_music_once_the_game_stays_selected_and_stops_it_when_you_move_on() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = true;
        MainWindow w = OpenGames(out FakeAudioOutput? output);

        Assert.True(WaitFor(() => w.Soundtrack.State is SoundtrackState.Playing or SoundtrackState.Loading, 4000));
        Assert.True(output.Opened || WaitFor(() => output.Opened));

        w.OnAction(InputAction.Down);                            // Desert Strike has no soundtrack
        Assert.False(w.Soundtrack.IsActive);
    });

    [Fact]
    public void With_autoplay_off_the_music_waits_for_the_button() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = false;
        try
        {
            MainWindow w = OpenGames(out _);
            WaitFor(() => false, 1200);                          // longer than the settling time
            Assert.False(w.Soundtrack.IsActive);
        }
        finally { Fixture.Services.Settings.AutoplaySoundtrack = true; }
    });

    // ---------------------------------------------------------------- on the Home page

    /// <summary>The Home page with the highlight on Altered Beast (the one with a soundtrack): the last of the "Recently added" row.</summary>
    private static MainWindow OpenHome(out FakeAudioOutput output)
    {
        FakeAudioOutput fake = output = new FakeAudioOutput();
        MainWindow window = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => fake)) { Width = 1440, Height = 900 };
        window.Show();
        window.ShowMainPages(0);
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void MoveToAlteredBeastOnHome(MainWindow w)
    {
        w.OnAction(InputAction.Down);
        w.OnAction(InputAction.Down);                            // the "Recently added" row
        for (int i = 0; i < 12; i++) w.OnAction(InputAction.Right);   // along to its last game
    }

    [Fact]
    public void On_the_home_page_the_music_follows_the_selected_game() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = true;
        MainWindow w = OpenHome(out FakeAudioOutput? output);
        Assert.False(w.Soundtrack.IsActive);                     // the first card has no soundtrack

        MoveToAlteredBeastOnHome(w);
        Assert.True(WaitFor(() => w.Soundtrack.State is SoundtrackState.Playing or SoundtrackState.Loading, 4000));
        Assert.True(w.Soundtrack.IsFor(Rom101));
        Assert.True(output.Opened || WaitFor(() => output.Opened));

        w.OnAction(InputAction.Left);                            // on to a game without one
        Assert.False(w.Soundtrack.IsActive);
    });

    [Fact]
    public void On_the_home_page_scrolling_past_a_game_stays_silent_and_autoplay_off_never_plays() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = false;
        try
        {
            MainWindow w = OpenHome(out _);
            MoveToAlteredBeastOnHome(w);
            WaitFor(() => false, 1200);                          // longer than the settling time
            Assert.False(w.Soundtrack.IsActive);
        }
        finally { Fixture.Services.Settings.AutoplaySoundtrack = true; }
    });

    [Fact]
    public void Leaving_the_home_page_stops_the_music_it_started() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = true;
        MainWindow w = OpenHome(out _);
        MoveToAlteredBeastOnHome(w);
        Assert.True(WaitFor(() => w.Soundtrack.IsFor(Rom101), 4000));

        w.OnAction(InputAction.PageRight);                       // another page
        Assert.True(WaitFor(() => !w.Soundtrack.IsActive, 2000));
    });

    [Fact]
    public void Leaving_the_list_stops_the_music() => Headless.Run(() =>
    {
        Fixture.Services.Settings.AutoplaySoundtrack = false;
        try
        {
            MainWindow w = OpenGames(out _);
            w.OnAction(InputAction.Soundtrack);
            Assert.True(WaitFor(() => w.Soundtrack.IsActive));
            w.OnAction(InputAction.Back);                        // back to the platforms
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.Soundtrack.IsActive);
        }
        finally { Fixture.Services.Settings.AutoplaySoundtrack = true; }
    });
}
