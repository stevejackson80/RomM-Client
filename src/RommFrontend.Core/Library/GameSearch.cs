namespace RommFrontend.Core.Library;

/// <summary>Ranks game titles against a typed query for the search box and suggestion dropdowns.</summary>
public static class GameSearch
{
    /// <summary>
    /// Lower is better, -1 means "no match". Every word typed must appear in the title
    /// (so "mario 3" finds "Super Mario Bros. 3"); titles that start with the query rank first,
    /// then titles where each word starts a word, then plain substring matches.
    /// </summary>
    public static int Rank(string title, string query)
    {
        string q = query.Trim();
        if (q.Length == 0) return 0;
        string[] words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => title.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0)) return -1;
        if (title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 0;
        if (words.All(w => StartsAWord(title, w))) return 1;
        return 2;
    }

    private static bool StartsAWord(string title, string word)
    {
        for (int i = title.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0;
             i = title.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
            if (i == 0 || !char.IsLetterOrDigit(title[i - 1])) return true;
        return false;
    }

    /// <summary>Best matches first (ties alphabetical), at most <paramref name="max"/>.</summary>
    public static IReadOnlyList<T> Best<T>(IEnumerable<T> items, Func<T, string> title, string query, int max)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        return items.Select(i => (Item: i, Title: title(i), Rank: Rank(title(i), query)))
                    .Where(x => x.Rank >= 0)
                    .OrderBy(x => x.Rank)
                    .ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase)
                    .Take(max)
                    .Select(x => x.Item)
                    .ToList();
    }
}
