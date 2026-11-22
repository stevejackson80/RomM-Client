namespace RommFrontend.Core.Updates;

/// <summary>GitHub is refusing requests from this address for now (its limit for programs that aren't signed in was used up).</summary>
public sealed class UpdateRateLimitedException(DateTimeOffset? resetsAt) : Exception("GitHub is limiting update checks from this network for now.")
{
    /// <summary>When the limit starts again, if GitHub said.</summary>
    public DateTimeOffset? ResetsAt { get; } = resetsAt;
}
