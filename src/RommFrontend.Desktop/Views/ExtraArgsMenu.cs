namespace RommFrontend.Desktop.Views;

/// <summary>Wording for the "Extra arguments" option: command-line arguments added when an emulator is started.</summary>
internal static class ExtraArgsMenu
{
    /// <summary>What the menu row shows beside the label.</summary>
    public static string Value(string current) => current.Length == 0 ? "None" : current;

    /// <summary>The heading over the keyboard.</summary>
    public static string Title(string emulatorName) => $"Extra arguments for {emulatorName}";
}
