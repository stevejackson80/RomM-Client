namespace RommClient.Contracts;

/// <summary>What a player thinks of the app.</summary>
public sealed class FeedbackReport
{
    public ClientInfo Client { get; set; } = new();

    /// <summary>1 (poor) to 5 (great); null when not given.</summary>
    public int? Rating { get; set; }

    public string Message { get; set; } = "";

    /// <summary>An email address, only if the player wants a reply. Kept on the server and never put in a public place.</summary>
    public string? Contact { get; set; }
}
