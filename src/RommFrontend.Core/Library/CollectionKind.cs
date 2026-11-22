namespace RommFrontend.Core.Library;

/// <summary>The kinds of collection RomM offers, in the order the Collections page lists them.</summary>
public static class CollectionKind
{
    public const string Mine = "mine";
    public const string Smart = "smart";
    public const string Genre = "genre";
    public const string Franchise = "franchise";
    public const string Company = "company";
    public const string Mode = "mode";
    public const string Series = "collection";

    /// <summary>The automatic collections RomM builds from game data, as the <c>type</c> it expects when asked.</summary>
    public static readonly IReadOnlyList<string> Virtual = [Genre, Franchise, Company, Mode, Series];

    public static readonly IReadOnlyList<string> All = [Mine, Smart, .. Virtual];

    public static string Heading(string kind) => kind switch
    {
        Mine => "My collections",
        Smart => "Smart collections",
        Genre => "Genres",
        Franchise => "Franchises",
        Company => "Companies",
        Mode => "Game modes",
        Series => "Series",
        _ => "Collections",
    };
}
