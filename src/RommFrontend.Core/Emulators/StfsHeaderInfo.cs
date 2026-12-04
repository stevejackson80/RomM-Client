namespace RommFrontend.Core.Emulators;

/// <summary>What the first bytes of a package say about it (enough to decide where it belongs without reading the rest).</summary>
/// <param name="Magic">"CON ", "LIVE" or "PIRS".</param>
/// <param name="ContentType">What kind of content it is (2 is downloadable content).</param>
/// <param name="TitleId">The game it is for.</param>
/// <param name="DisplayName">Its name, such as "Pack 1".</param>
/// <param name="TitleName">The name of the game it is for, such as "Project Gotham Racing 3" (may be empty).</param>
/// <param name="HeaderSize">The "header size" field; the first data block starts after it, rounded up to 4 KB.</param>
/// <param name="LicenseMask">The licence bits the package grants, which a game asks about before it uses the content.</param>
public sealed record StfsHeaderInfo(string Magic, uint ContentType, uint TitleId, string DisplayName, string TitleName, uint HeaderSize, uint LicenseMask)
{
    public long FirstBlockOffset => (HeaderSize + 0xFFFL) & ~0xFFFL;
}
