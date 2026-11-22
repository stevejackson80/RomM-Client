namespace RommFrontend.Desktop.Views;

/// <param name="Cancelled">The player backed out (Esc, or the Back button) instead of choosing Done. Callers that do not care still get the text typed so far.</param>
public sealed record KeyboardResult(string Text, Suggestion? Picked, bool Cancelled = false);
