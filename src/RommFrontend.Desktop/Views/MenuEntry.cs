using RommFrontend.Desktop.Ui;

namespace RommFrontend.Desktop.Views;

/// <summary>
/// One row in a <see cref="MenuPanel"/>. <paramref name="Icon"/> names one of <see cref="Icons"/>; <paramref name="Leading"/>, when
/// given, is shown instead (a profile picture).
/// </summary>
public sealed record MenuEntry(string Icon, string Label, string? Detail = null, bool Danger = false, Avalonia.Controls.Control? Leading = null);
