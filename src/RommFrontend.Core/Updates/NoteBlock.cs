namespace RommFrontend.Core.Updates;

/// <summary>One piece of a release's notes with its markdown symbols removed.</summary>
public sealed record NoteBlock(NoteKind Kind, string Text);
