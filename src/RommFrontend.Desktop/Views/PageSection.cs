namespace RommFrontend.Desktop.Views;

/// <summary>A heading and the rows under it. A null heading draws no title (just a gap).</summary>
public sealed record PageSection(string? Title, IReadOnlyList<PageRow> Rows);
