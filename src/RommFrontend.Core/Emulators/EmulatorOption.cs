namespace RommFrontend.Core.Emulators;

/// <summary>
/// A setting the player can change without knowing the emulator's command line: an on/off switch or a list of values.
/// Nothing chosen means "leave it to the emulator" (or to the level above: a game follows its platform).
/// </summary>
/// <param name="DefaultValue">The choice that is the emulator's own default, so the player can be told what "default" means; null when it isn't known or depends on the computer.</param>
public sealed record EmulatorOption(string Id, string Label, string Description, IReadOnlyList<OptionChoice> Choices, string? DefaultValue = null)
{
    /// <summary>An on/off option.</summary>
    public static EmulatorOption Switch(string id, string label, string description, string onArguments, string offArguments, string? defaultValue = null) =>
        new(id, label, description, [new("on", "On", onArguments), new("off", "Off", offArguments)], defaultValue);

    /// <summary>An on/off option that is a value in the emulator's settings file.</summary>
    public static EmulatorOption ConfigSwitch(string id, string label, string description, string section, string key, string onValue, string offValue, string? defaultValue = null) =>
        new(id, label, description,
            [new("on", "On", "", Config: [new(section, key, onValue)]), new("off", "Off", "", Config: [new(section, key, offValue)])], defaultValue);

    /// <summary>True when choosing a value changes the emulator's settings file (so it has to be put back when the choice is removed).</summary>
    public bool IsConfigOption => Choices.Any(c => c.Config is { Count: > 0 });

    /// <summary>The emulator's own default, when it is known and offered on this system.</summary>
    public OptionChoice? DefaultChoice(EmulatorHost host) => Find(DefaultValue, host);

    public bool IsSwitch => Choices.Count == 2 && Choices[0].Value == "on" && Choices[1].Value == "off";

    public IReadOnlyList<OptionChoice> ChoicesFor(EmulatorHost host) => Choices.Where(c => !c.WindowsOnly || !host.IsLinux).ToList();

    /// <summary>The choice stored under this id, or null when there is none (or it no longer exists, or isn't offered on this system).</summary>
    public OptionChoice? Find(string? value, EmulatorHost host) =>
        string.IsNullOrEmpty(value) ? null : ChoicesFor(host).FirstOrDefault(c => c.Value == value);
}
