using Avalonia.Controls;

namespace RommFrontend.Desktop.Views;

/// <summary>One line of an <see cref="ActionsPage"/>: what it is called, the value beside it, and what choosing it does.</summary>
/// <param name="Detail">The value shown at the right; asked for again every time the page is shown or something was done, so it stays true.</param>
/// <param name="Run">What happens when it is chosen; the page is redrawn afterwards.</param>
public sealed record PageRow(string Icon, string Label, Func<string?>? Detail, Func<Task> Run, bool Danger = false, Control? Leading = null);
