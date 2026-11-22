namespace RommFrontend.Core.Library;

/// <summary>A section of the Collections page.</summary>
public sealed record CollectionSection(string Kind, string Heading, IReadOnlyList<RommCollection> Collections);
