namespace RommFrontend.Core.Api;

/// <summary>The signed-in user as the server describes them.</summary>
public sealed record UserProfile(int Id, string Username, string? AvatarPath);
