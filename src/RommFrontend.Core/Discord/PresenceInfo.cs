namespace RommFrontend.Core.Discord;

/// <summary>What the player is doing, as shown on their Discord profile.</summary>
public sealed record PresenceInfo(string Game, string Platform, string Emulator, DateTimeOffset StartedAt);
