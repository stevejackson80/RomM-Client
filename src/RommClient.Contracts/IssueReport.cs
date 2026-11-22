namespace RommClient.Contracts;

/// <summary>A problem described by the player. These are also opened as an issue on GitHub (without the contact address).</summary>
public sealed class IssueReport
{
    public ClientInfo Client { get; set; } = new();

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public string? StepsToReproduce { get; set; }

    /// <summary>The part of the app the problem is in, as the player chose it ("Emulator", "Controller or input"...).</summary>
    public string? Area { get; set; }

    /// <summary>The platform involved, if any (for example "PlayStation 3").</summary>
    public string? Platform { get; set; }

    /// <summary>The emulator involved, if any.</summary>
    public string? Emulator { get; set; }

    /// <summary>What the player agreed to attach: what the app has been doing, the emulator's log and the controller's details.</summary>
    public string? Details { get; set; }

    /// <summary>An email address, only if the player wants a reply. Kept on the server and never put in the GitHub issue.</summary>
    public string? Contact { get; set; }
}
