using RommFrontend.Core.Saves;
using RommFrontend.Desktop.Services;

namespace RommFrontend.Desktop.Tests;

public sealed class SaveDescriptionTests
{
    private static SaveItem Item(string slot, SaveKind kind = SaveKind.Save) => new(slot, kind, "x", "azahar");

    [Fact]
    public void A_game_with_a_cartridge_save_and_extra_data_lists_two_different_lines()
    {
        // New Super Mario Bros. 2 on the 3DS keeps both; the question must not show "In-game save" twice
        var lines = new[] { Item("autosave"), Item("extdata") }.Select(PlayService.Describe).ToList();
        Assert.Equal(["In-game save", "In-game extra data"], lines);
        Assert.Equal(lines.Count, lines.Distinct().Count());
    }

    [Fact]
    public void A_resume_point_keeps_its_own_name()
    {
        Assert.Equal("Saved position (resume point)", PlayService.Describe(Item("autostate", SaveKind.State)));
    }
}
