namespace RommFrontend.Core.Controllers;

/// <summary>A platform's controller: what it has on it, in the order the screen lists it, and any switches it has.</summary>
public sealed record PlatformController(string Name, IReadOnlyList<ControllerSlot> Slots)
{
    public IReadOnlyList<ControllerToggle> Toggles { get; init; } = [];

    public ControllerSlot? Find(string id) => Slots.FirstOrDefault(s => s.Id == id);
}
