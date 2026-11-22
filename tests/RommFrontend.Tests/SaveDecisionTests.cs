using RommFrontend.Core.Saves;

namespace RommFrontend.Tests;

/// <summary>Tests for save decision.</summary>
public sealed class SaveDecisionTests
{
    private static LocalCopy Local(string hash) => new(hash, DateTimeOffset.UtcNow, 10);
    private static ServerCopy Server(string stamp, string? hash = null) => new(1, stamp, hash, DateTimeOffset.UtcNow, 10, null);
    private static SyncRecord Last(string local, string server) => new() { LocalHash = local, ServerStamp = server };

    [Fact] public void Nothing_anywhere_is_nothing_to_do() => Assert.Equal(SaveAction.None, SaveDecision.Decide(null, null, null));
    [Fact] public void Only_this_computer_has_a_save_so_it_goes_up() => Assert.Equal(SaveAction.Upload, SaveDecision.Decide(Local("a"), null, null));
    [Fact] public void Only_the_server_has_a_save_so_it_comes_down() => Assert.Equal(SaveAction.Download, SaveDecision.Decide(null, Server("s"), null));
    [Fact] public void Identical_contents_need_nothing() => Assert.Equal(SaveAction.None, SaveDecision.Decide(Local("ABC"), Server("s", "abc"), null));
    [Fact] public void Two_different_saves_never_synced_before_are_a_conflict() => Assert.Equal(SaveAction.Conflict, SaveDecision.Decide(Local("a"), Server("s"), null));
    [Fact] public void Nothing_changed_since_the_last_sync() => Assert.Equal(SaveAction.None, SaveDecision.Decide(Local("a"), Server("s"), Last("a", "s")));
    [Fact] public void Only_this_computer_changed() => Assert.Equal(SaveAction.Upload, SaveDecision.Decide(Local("b"), Server("s"), Last("a", "s")));
    [Fact] public void Only_the_server_changed() => Assert.Equal(SaveAction.Download, SaveDecision.Decide(Local("a"), Server("t"), Last("a", "s")));
    [Fact] public void Both_changed_is_a_conflict() => Assert.Equal(SaveAction.Conflict, SaveDecision.Decide(Local("b"), Server("t"), Last("a", "s")));
    [Fact] public void A_save_removed_here_is_offered_again_from_the_server() => Assert.Equal(SaveAction.Download, SaveDecision.Decide(null, Server("s"), Last("a", "s")));
}
