using RommFrontend.Core.Input;

namespace RommFrontend.Core.Controllers;

/// <summary>
/// Which way a pad's buttons are labelled (Xbox, PlayStation or Nintendo), from the rules in <c>Data/padstyles.txt</c>: an exact
/// USB product, then words in the pad's name, then what the vendor makes. The controller database says which controls a pad has but
/// not what is printed on them, so this is a table of knowledge rather than something read off the device.
/// </summary>
public sealed class PadStyles
{
    /// <summary>A pad's drawing style chosen by words in its name (and its maker, when one is given).</summary>
    private sealed record NameRule(InputSource Style, string? Vendor, string[] Words);

    private readonly Dictionary<(int Vendor, int Product), InputSource> _products = [];
    private readonly List<NameRule> _names = [];
    private readonly Dictionary<int, InputSource> _vendors = [];

    public static PadStyles Default => _default.Value;

    private static readonly Lazy<PadStyles> _default = new(() =>
    {
        using (Stream? stream = typeof(PadStyles).Assembly.GetManifestResourceStream("padstyles.txt"))
        {
            if (stream is null) return new PadStyles();
            using (StreamReader reader = new(stream))
            {
                return Parse(reader.ReadToEnd());
            }
        }
    });

    public static PadStyles Parse(string text)
    {
        PadStyles styles = new();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            string[] part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (part.Length < 3 || StyleOf(part[1]) is not { } style) continue;
            switch (part[0])
            {
                case "product":
                    foreach (string? id in part.Skip(2))
                        if (id.Split(':') is [string v, string p] && int.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out int vendor) && int.TryParse(p, System.Globalization.NumberStyles.HexNumber, null, out int product))
                            styles._products[(vendor, product)] = style;
                    break;
                case "name" when part.Length >= 4:
                    styles._names.Add(new NameRule(style, part[2] == "*" ? null : part[2].ToLowerInvariant(), [.. part.Skip(3).Select(w => w.ToLowerInvariant())]));
                    break;
                case "vendor":
                    foreach (string? id in part.Skip(2))
                        if (int.TryParse(id, System.Globalization.NumberStyles.HexNumber, null, out int vendor)) styles._vendors[vendor] = style;
                    break;
            }
        }
        return styles;
    }

    private static InputSource? StyleOf(string text) => text switch
    {
        "xbox" => InputSource.Xbox, "playstation" => InputSource.PlayStation, "nintendo" => InputSource.Nintendo, _ => null,
    };

    /// <summary>The style for the pad, or null when no rule says (the caller then uses Xbox).</summary>
    public InputSource? Find(int vendorId, int productId, params string[] names)
    {
        if (_products.TryGetValue((vendorId, productId), out InputSource exact)) return exact;
        HashSet<string> words = names.SelectMany(Words).ToHashSet();
        string vendor = vendorId.ToString("x4");
        foreach (NameRule rule in _names)
            if ((rule.Vendor is null || rule.Vendor == vendor) && rule.Words.Any(w => Matches(words, w))) return rule.Style;
        return _vendors.TryGetValue(vendorId, out InputSource made) ? made : null;
    }

    private static bool Matches(HashSet<string> words, string rule) =>
        rule.EndsWith('*') ? words.Any(w => w.StartsWith(rule[..^1], StringComparison.Ordinal)) : words.Contains(rule);

    /// <summary>The words of a name: lower case, hyphens and apostrophes dropped (Joy-Con is joycon), anything else not a letter or digit a break.</summary>
    internal static IEnumerable<string> Words(string name) =>
        new string([.. name.ToLowerInvariant().Where(c => c != '-' && c != '\'').Select(c => char.IsLetterOrDigit(c) ? c : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
