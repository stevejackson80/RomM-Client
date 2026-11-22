namespace RommClient.Web.Services;

/// <summary>
/// A release's version ordered the way semantic versions are, so the newest release is found by its number and never by where it
/// happens to sit in a list: 1.0.0 is newer than 1.0.0-rc.2, which is newer than 1.0.0-rc.1; 0.10.0 is newer than 0.9.0.
/// </summary>
public sealed class ReleaseVersion : IComparable<ReleaseVersion>
{
    private readonly int _major, _minor, _patch;
    private readonly string[] _pre;

    private ReleaseVersion(int major, int minor, int patch, string[] pre, string text)
    {
        (_major, _minor, _patch, _pre) = (major, minor, patch, pre);
        Text = text;
    }

    /// <summary>The version as written without a leading "v" or build information, for example "1.0.0-rc.1".</summary>
    public string Text { get; }

    public static ReleaseVersion? Parse(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string text = tag.Trim().TrimStart('v', 'V');
        int plus = text.IndexOf('+');
        if (plus >= 0) text = text[..plus];                       // build information does not count

        int dash = text.IndexOf('-');
        string core = dash >= 0 ? text[..dash] : text;
        string[] pre = dash >= 0 ? text[(dash + 1)..].Split('.', StringSplitOptions.RemoveEmptyEntries) : [];

        string[] parts = core.Split('.');
        if (parts.Length is < 2 or > 3 || !int.TryParse(parts[0], out int major) || !int.TryParse(parts[1], out int minor)) return null;
        int patch = 0;
        if (parts.Length == 3 && !int.TryParse(parts[2], out patch)) return null;
        if (major < 0 || minor < 0 || patch < 0) return null;
        return new ReleaseVersion(major, minor, patch, pre, text);
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null) return 1;
        int core = (_major, _minor, _patch).CompareTo((other._major, other._minor, other._patch));
        if (core != 0) return core;

        // The same number: a release is newer than any pre-release of it.
        if (_pre.Length == 0 || other._pre.Length == 0) return other._pre.Length.CompareTo(_pre.Length);

        for (int i = 0; i < Math.Min(_pre.Length, other._pre.Length); i++)
        {
            string a = _pre[i];
            string b = other._pre[i];
            bool aNumber = long.TryParse(a, out long an);
            bool bNumber = long.TryParse(b, out long bn);
            int c = (aNumber, bNumber) switch
            {
                (true, true) => an.CompareTo(bn),                 // rc.10 is newer than rc.9
                (true, false) => -1,                              // numbers come before words
                (false, true) => 1,
                _ => string.CompareOrdinal(a, b),
            };
            if (c != 0) return c;
        }
        return _pre.Length.CompareTo(other._pre.Length);          // rc is older than rc.1
    }

    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) > 0;

    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) < 0;

    public override string ToString() => Text;
}
