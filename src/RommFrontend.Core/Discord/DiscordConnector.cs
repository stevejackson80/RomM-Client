namespace RommFrontend.Core.Discord;

/// <summary>Opens a connection, or returns null when Discord is not running.</summary>
public delegate Task<IDiscordConnection?> DiscordConnector(CancellationToken ct);
