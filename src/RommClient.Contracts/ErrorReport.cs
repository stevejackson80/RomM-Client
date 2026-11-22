namespace RommClient.Contracts;

/// <summary>An error the player chose to send (never sent by itself).</summary>
public sealed class ErrorReport
{
    public ClientInfo Client { get; set; } = new();

    /// <summary>A short summary, for example "PCSX2 closed unexpectedly".</summary>
    public string Title { get; set; } = "";

    /// <summary>What the app showed: the message of the error.</summary>
    public string Message { get; set; } = "";

    /// <summary>More technical detail the player agreed to send: a stack trace or the end of the emulator's output.</summary>
    public string? Details { get; set; }

    /// <summary>The platform and emulator involved, if any (for example "PlayStation 3" and "RPCS3").</summary>
    public string? Platform { get; set; }

    public string? Emulator { get; set; }

    /// <summary>Anything the player added.</summary>
    public string? Note { get; set; }
}
