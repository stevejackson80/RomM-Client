namespace RommClient.Contracts;

/// <summary>How much of each part a report may hold. The server enforces them; the app trims to them before sending.</summary>
public static class ReportLimits
{
    public const int AppVersion = 32;
    public const int Os = 120;
    public const int Architecture = 16;
    public const int Title = 120;

    /// <summary>How long the app lets a player's short description of a problem be.</summary>
    public const int BriefTitle = 60;
    public const int Message = 4_000;
    public const int Description = 8_000;
    public const int Steps = 4_000;
    public const int Note = 2_000;
    public const int Details = 32_000;
    public const int Name = 80;      // platform, emulator
    public const int Contact = 200;

    /// <summary>The most a whole request may be, in bytes.</summary>
    public const int RequestBytes = 128 * 1024;
}
