using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator exit.</summary>
public class EmulatorExitTests
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(20);

    [Fact]
    public void A_normal_close_after_playing_is_not_a_failure() =>
        Assert.Null(EmulatorExit.Describe("RetroArch", 0, Long, false, ""));

    [Fact]
    public void A_close_the_player_asked_for_is_never_a_failure() =>
        Assert.Null(EmulatorExit.Describe("RetroArch", 1, TimeSpan.FromSeconds(1), true, ""));

    [Fact]
    public void Closing_at_once_is_a_failure_even_with_a_clean_exit_code()
    {
        string? text = EmulatorExit.Describe("RetroArch", 0, TimeSpan.FromMilliseconds(300), false, "");
        Assert.NotNull(text);
        Assert.Contains("closed again after a moment", text);
        Assert.Contains("did not say why", text);
        Assert.Contains("Options", text);
    }

    [Fact]
    public void An_error_exit_code_is_reported_with_what_the_emulator_printed()
    {
        string? text = EmulatorExit.Describe("Dolphin", 3, Long, false, "first\nCould not read the disc image");
        Assert.NotNull(text);
        Assert.Contains("exit code 3", text);
        Assert.Contains("after 1200 seconds", text);
        Assert.Contains("Could not read the disc image", text);
        Assert.DoesNotContain("did not say why", text);
    }

    [Fact]
    public void Known_windows_codes_are_explained()
    {
        string? text = EmulatorExit.Describe("PCSX2", unchecked((int)0xC0000135), TimeSpan.FromSeconds(1), false, "");
        Assert.Contains("0xC0000135", text);
        Assert.Contains("library", text);
    }

    [Fact]
    public void Only_the_last_lines_of_output_are_shown()
    {
        string output = string.Join("\n", Enumerable.Range(1, 30).Select(i => "line" + i));
        string text = EmulatorExit.Describe("X", 1, Long, false, output)!;
        Assert.Contains("line30", text);
        Assert.DoesNotContain("line1\n", text);
    }
}
