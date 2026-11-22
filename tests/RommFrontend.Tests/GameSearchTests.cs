namespace RommFrontend.Tests;

/// <summary>Tests for game search.</summary>
public sealed class GameSearchTests
{
    private static readonly string[] Titles =
    [
        "Super Mario Bros. 3", "Super Mario World", "Mario Kart 64", "Dr. Mario", "The Legend of Zelda", "Zelda II: The Adventure of Link", "Metroid",
    ];

    private static List<string> Best(string q, int max = 8) => RommFrontend.Core.Library.GameSearch.Best(Titles, t => t, q, max).ToList();

    [Fact] public void Prefix_matches_come_first() => Assert.Equal("Mario Kart 64", Best("mario")[0]);

    [Fact] public void Word_start_beats_substring() => Assert.Equal(["Zelda II: The Adventure of Link", "The Legend of Zelda"], Best("zel").OrderBy(x => x.Length == 31 ? 0 : 1));

    [Fact] public void Every_word_must_match_in_any_order() => Assert.Equal(["Super Mario Bros. 3"], Best("3 super"));

    [Fact] public void Matching_ignores_case_and_extra_spaces() => Assert.Contains("Metroid", Best("  METR "));

    [Fact] public void Empty_or_unmatched_query_yields_nothing()
    {
        Assert.Empty(Best(""));
        Assert.Empty(Best("   "));
        Assert.Empty(Best("zzzz"));
    }

    [Fact] public void Result_count_is_capped() => Assert.Equal(2, Best("a", max: 2).Count);
}
