namespace RommFrontend.Core.Storage;

/// <summary>The list of accounts on this computer and which one is active.</summary>
public sealed class AccountIndex
{
    public List<AccountEntry> Accounts { get; set; } = new();
    public string? ActiveId { get; set; }
}
