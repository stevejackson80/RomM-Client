namespace RommFrontend.Core.Stats;

/// <summary>The game states RomM tracks (the server stores these exact strings).</summary>
public static class RomStatus
{
    public const string Incomplete = "incomplete";
    public const string Finished = "finished";
    public const string Completed100 = "completed_100";
    public const string Retired = "retired";
    public const string NeverPlaying = "never_playing";

    public static readonly IReadOnlyList<string> All = [Incomplete, Finished, Completed100, Retired, NeverPlaying];

    public static string Display(string? status) => status switch
    {
        Incomplete => "Incomplete",
        Finished => "Finished",
        Completed100 => "Completed 100%",
        Retired => "Retired",
        NeverPlaying => "Never playing",
        _ => "Not set",
    };
}
