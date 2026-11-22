namespace RommFrontend.Desktop.Views;

/// <summary>One dropdown/side-list entry offered while typing.</summary>
public sealed record Suggestion(string Title, string? Detail, object? Tag);
