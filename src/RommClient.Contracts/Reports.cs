namespace RommClient.Contracts;

/// <summary>What a report is: an error the player chose to send, feedback, or a problem they describe.</summary>
public enum ReportKind
{
    Error = 0,
    Feedback = 1,
    Issue = 2,
}

/// <summary>Which copy of the app is sending, so a report can be matched to a version. Nothing that names the player.</summary>
public sealed class ClientInfo
{
    /// <summary>The app's version, for example "0.8.3" ("website" for a report made on the website).</summary>
    public string AppVersion { get; set; } = "";

    /// <summary>The operating system, for example "Windows 11 (10.0.26100)".</summary>
    public string Os { get; set; } = "";

    /// <summary>The processor architecture, for example "X64".</summary>
    public string Architecture { get; set; } = "";
}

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

/// <summary>A problem described by the player. These are also opened as an issue on GitHub (without the contact address).</summary>
public sealed class IssueReport
{
    public ClientInfo Client { get; set; } = new();

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public string? StepsToReproduce { get; set; }

    /// <summary>The end of the app's log, only if the player agreed to attach it.</summary>
    public string? Details { get; set; }

    /// <summary>An email address, only if the player wants a reply. Kept on the server and never put in the GitHub issue.</summary>
    public string? Contact { get; set; }
}

/// <summary>The answer to a report that was stored.</summary>
/// <param name="Id">The report's reference, to quote if the player writes in about it.</param>
/// <param name="IssueUrl">Where the issue is on GitHub, when one was opened (only for an <see cref="IssueReport"/>, and only once GitHub has taken it).</param>
public sealed record ReportReceipt(Guid Id, string? IssueUrl);

/// <summary>A refusal that says what is wrong with the report, field by field.</summary>
public sealed record ReportProblem(string Title, IReadOnlyDictionary<string, string[]> Errors);

/// <summary>How much of each part a report may hold. The server enforces them; the app trims to them before sending.</summary>
public static class ReportLimits
{
    public const int AppVersion = 32;
    public const int Os = 120;
    public const int Architecture = 16;
    public const int Title = 120;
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
