using RommFrontend.Core.Library;

namespace RommFrontend.Desktop.Views;

/// <summary>One line of the Collections page: a section heading or a collection.</summary>
public sealed class CollectionRow
{
    public string? Heading { get; init; }
    public RommCollection? Collection { get; init; }
    public int Count { get; init; }

    public bool IsHeading => Heading != null;
    public string Name => Collection?.Name ?? "";
    public string CountText => Count == 1 ? "1 game" : $"{Count} games";
}
