namespace RommFrontend.Desktop.Views;

/// <summary>How the on-screen keyboard behaves for one use: its title, length and whether it takes several lines.</summary>
public sealed class KeyboardOptions
{
    public string Title { get; init; } = "";
    public string Initial { get; init; } = "";

    /// <summary>A line or two under the title saying what is wanted (wraps).</summary>
    public string Subtitle { get; init; } = "";

    /// <summary>The most characters that can be typed.</summary>
    public int MaxLength { get; init; } = 200;

    /// <summary>Show how many characters have been typed out of <see cref="MaxLength"/>.</summary>
    public bool ShowCount { get; init; }

    /// <summary>Several lines: a key adds a new line (for text such as steps to repeat a problem).</summary>
    public bool Multiline { get; init; }

    /// <summary>Show dots instead of characters (passwords / tokens).</summary>
    public bool Masked { get; init; }

    /// <summary>Matches for the text typed so far, best first. Null = no suggestion list.</summary>
    public Func<string, IReadOnlyList<Suggestion>>? Suggest { get; init; }

    /// <summary>Called on every edit so the screen behind can update live.</summary>
    public Action<string>? TextChanged { get; init; }
}
