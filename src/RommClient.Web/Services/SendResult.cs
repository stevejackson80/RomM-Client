namespace RommClient.Web.Services;

/// <summary>What happened when the website sent a report to the API.</summary>
public sealed record SendResult(bool Ok, string? Reference, string? Problem)
{
    public static SendResult Sent(string reference) => new(true, reference, null);

    public static SendResult Failed(string problem) => new(false, null, problem);
}
