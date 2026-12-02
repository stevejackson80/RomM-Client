using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using RommFrontend.Core.Api;
using RommFrontend.Core.Input;
using RommFrontend.Core.Library;
using RommFrontend.Desktop.Services;
using RommFrontend.Desktop.Views;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for the question asked when a game has new or different files on the server.</summary>
public sealed class ContentChangesDialogTests
{
    private static readonly RommRom Pinball = new() { Id = 306, Name = "Pinball FX2", PlatformSlug = "xbox360" };

    private static ContentChanges Changes(int extras) => new(
        [
            new ContentChange("Game.zip", 336_855_591, ContentGroup.Game, IsNew: false),
            new ContentChange("tu00000001_00000000", 2_127_872, ContentGroup.Update, IsNew: true),
            ..Enumerable.Range(1, extras).Select(i => new ContentChange($"Table pack {i}.zip", 180_000_000, ContentGroup.Extra, IsNew: i % 2 == 1)),
        ]);

    [Fact]
    public void The_question_groups_the_files_names_each_and_says_what_the_three_answers_do()
    {
        string text = PlayService.ChangesText(Pinball, Changes(2));

        Assert.Contains("Pinball FX2", text);
        Assert.True(text.IndexOf("Game files:", StringComparison.Ordinal) < text.IndexOf("Updates:", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Updates:", StringComparison.Ordinal) < text.IndexOf("Extra content:", StringComparison.Ordinal));
        Assert.Contains("Game.zip (changed,", text);
        Assert.Contains("tu00000001_00000000 (new,", text);
        Assert.Contains("Table pack 2.zip (changed,", text);
        Assert.Contains("The game itself is different", text);        // the game is downloaded again
        Assert.Contains("Ignore starts the game as it is", text);
        Assert.DoesNotContain("please", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_long_list_shows_six_files_in_a_group_and_counts_the_rest()
    {
        string text = PlayService.ChangesText(Pinball, Changes(9));

        Assert.Equal(6, text.Split('\n').Count(l => l.StartsWith("•  Table pack", StringComparison.Ordinal)));
        Assert.Contains("and 3 more", text);
    }

    [Fact]
    public void Extra_content_alone_does_not_say_the_game_is_downloaded_again()
    {
        string text = PlayService.ChangesText(Pinball, new ContentChanges([new ContentChange("Aliens vs.zip", 1_000_000, ContentGroup.Extra, IsNew: true)]));

        Assert.DoesNotContain("The game itself", text);
        Assert.DoesNotContain("Game files:", text);
        Assert.Contains("Aliens vs.zip (new,", text);
    }

    [Fact]
    public void The_buttons_mean_download_ignore_and_cancel_and_dismissing_the_dialog_is_a_cancel()
    {
        Assert.Equal(ChangesChoice.Download, PlayService.ChoiceFor(0));
        Assert.Equal(ChangesChoice.Ignore, PlayService.ChoiceFor(1));
        Assert.Equal(ChangesChoice.Cancel, PlayService.ChoiceFor(2));
        Assert.Equal(ChangesChoice.Cancel, PlayService.ChoiceFor(-1));
    }

    [Fact]
    public void A_failure_is_told_in_the_apps_own_words_or_a_fixed_sentence_never_a_raw_exception()
    {
        Assert.Equal("The server said no.", PlayService.ReasonFor(new RommApiException("The server said no."), "Failed."));
        Assert.Equal("Nothing to install.", PlayService.ReasonFor(new InvalidOperationException("Nothing to install."), "Failed."));

        string other = PlayService.ReasonFor(new NullReferenceException("Object reference not set to an instance of an object."), "Something went wrong while installing.");
        Assert.StartsWith("Something went wrong while installing.", other);
        Assert.DoesNotContain("Object reference", other);
    }

    [Fact]
    public void The_dialog_offers_download_ignore_and_cancel_and_back_answers_no() => Headless.Run(() =>
    {
        MainWindow w = new(Fixture.Services, new SoundtrackPlayer(Fixture.Services, () => new FakeAudioOutput())) { Width = 1440, Height = 900 };
        w.Show();
        w.ShowMainPages(0);
        Settle();

        Task<int> task = w.ChoiceAsync("New files on the server", PlayService.ChangesText(Pinball, Changes(3)), 0, ["Download", "Ignore", "Cancel"]);
        Settle();
        Shot(w, "new-files-dialog");

        List<string> buttons = w.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string ?? "").Where(c => c is "Download" or "Ignore" or "Cancel").ToList();
        Assert.Equal(["Download", "Ignore", "Cancel"], buttons);
        w.OnAction(InputAction.Back); Settle();
        Assert.Equal(-1, task.Result);
    });

    private static void Settle()
    {
        for (int i = 0; i < 4; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Saves a picture when ROMM_SCREENSHOT_DIR is set (for looking at the result; asserts nothing).</summary>
    private static void Shot(MainWindow w, string name)
    {
        Settle();
        if (Environment.GetEnvironmentVariable("ROMM_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
#pragma warning disable CS0618
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }
}
