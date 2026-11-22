namespace RommFrontend.Core.Controllers;

/// <summary>A setting of a platform's controller that is on or off rather than a control (for example an inverted stick).</summary>
public sealed record ControllerToggle(string Id, string Label);
