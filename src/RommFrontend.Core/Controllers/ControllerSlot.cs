namespace RommFrontend.Core.Controllers;

/// <summary>One control on a platform's own controller, and the control on a gamepad it is on unless the player chooses another.</summary>
/// <param name="Id">Stable name used when storing the choice. For RetroArch platforms it is the RetroPad control the core reads.</param>
/// <param name="Label">What the platform's controller calls it ("A", "Cross", "C-Up").</param>
/// <param name="Default">The gamepad control used with no choice made: a best guess at where it sits on the pad.</param>
public sealed record ControllerSlot(string Id, string Label, PadControl Default);
