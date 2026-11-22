using RommFrontend.Core.Saves;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

/// <summary>Tests for save description.</summary>
public sealed class SaveDescriptionTests
{
    private static readonly DateTimeOffset Time = new(2026, 11, 11, 15, 6, 0, TimeSpan.Zero);

    private static SaveStatus Status(string slot, SaveKind kind = SaveKind.Save, DateTimeOffset? server = null) =>
        new(new SaveItem(slot, kind, "x", "azahar"), null, new ServerCopy(1, "s", null, server ?? Time, 1, null), SaveAction.Download);

    [Fact]
    public void A_cartridge_save_and_its_extra_data_are_one_line_because_to_the_player_they_are_one_save()
    {
        List<string> lines = PlayService.Lines([Status("autosave"), Status("extdata", server: Time.AddSeconds(2))]);
        string line = Assert.Single(lines);
        Assert.Contains("In-game save", line);
        Assert.DoesNotContain("extra data", line);
        Assert.Contains("none on this computer", line);
    }

    [Fact]
    public void A_resume_point_is_listed_apart_from_the_in_game_save()
    {
        List<string> lines = PlayService.Lines([Status("autosave"), Status("autostate", SaveKind.State)]);
        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.Contains("resume point"));
    }
}
