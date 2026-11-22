namespace RommClient.Api.Background;

/// <summary>How long the reports API keeps reports and how many one address may send (the "Reports" section of its settings).</summary>
public sealed class ReportOptions
{
    public const string Section = "Reports";

    /// <summary>Reports older than this are deleted (their issues on GitHub stay).</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>How many reports one address may send in one window.</summary>
    public int RateLimitPerWindow { get; set; } = 10;

    public int RateLimitWindowMinutes { get; set; } = 10;

    /// <summary>
    /// Believe the X-Forwarded-For header of a proxy in front of the API for the sender's address (needed for the rate limit to
    /// see the real sender behind a reverse proxy). Leave off when the API is reachable without one: it can then be faked.
    /// </summary>
    public bool TrustForwardedHeaders { get; set; }
}
