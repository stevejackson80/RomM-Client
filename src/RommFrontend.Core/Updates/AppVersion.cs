using System.Text.RegularExpressions;

namespace RommFrontend.Core.Updates;

/// <summary>A version number such as 0.4.0 or 1.0.0-beta.1, ordered the way semantic versions are (a release is newer than its own pre-releases).</summary>
public sealed record AppVersion(int Major, int Minor, int Patch, string Suffix) : IComparable<AppVersion>
{
    private static readonly Regex Pattern = new(@"^v?(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.\-]+))?(?:\+.*)?$", RegexOptions.Compiled);

    public static AppVersion? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        Match m = Pattern.Match(text.Trim());
        if (!m.Success) return null;
        return new(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0, m.Groups[4].Value);
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;
        if (Suffix == other.Suffix) return 0;
        if (Suffix.Length == 0) return 1;           // 1.0.0 is newer than 1.0.0-beta
        if (other.Suffix.Length == 0) return -1;
        return ComparePrerelease(Suffix, other.Suffix);
    }

    private static int ComparePrerelease(string a, string b)
    {
        string[] x = a.Split('.'); string[] y = b.Split('.');
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
        {
            bool xn = int.TryParse(x[i], out int xi); bool yn = int.TryParse(y[i], out int yi);
            int c = xn && yn ? xi.CompareTo(yi) : xn ? -1 : yn ? 1 : string.CompareOrdinal(x[i], y[i]);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }

    public static bool operator >(AppVersion a, AppVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(AppVersion a, AppVersion b) => a.CompareTo(b) < 0;
    public static bool operator >=(AppVersion a, AppVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(AppVersion a, AppVersion b) => a.CompareTo(b) <= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Suffix.Length > 0 ? "-" + Suffix : "");
}
