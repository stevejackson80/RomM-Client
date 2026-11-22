using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>One footer entry: an action label and the button(s) that trigger it.</summary>
public sealed record Hint(string Label, params Glyph[] Buttons);
