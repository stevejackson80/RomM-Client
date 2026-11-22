using RommFrontend.Core.Reports;

namespace RommFrontend.Tests;

/// <summary>Tests for redactor.</summary>
public sealed class RedactorTests
{
    private static Redactor Make() => new("https://romm.example.org:8443/", ["hunter2-secret"], ["alice", "Bob"],
        @"C:\Users\steve", "steve", "STEVES-PC");

    [Fact]
    public void The_server_address_in_any_form_is_removed()
    {
        Redactor r = Make();
        Assert.Equal("GET [server]/api/roms failed", r.Clean("GET https://romm.example.org:8443/api/roms failed"));
        Assert.Equal("cannot reach [server]", r.Clean("cannot reach romm.example.org"));
        Assert.Equal("cannot reach [server]", r.Clean("cannot reach ROMM.EXAMPLE.ORG:8443"));
    }

    [Fact]
    public void The_profile_folder_user_name_and_computer_name_are_removed()
    {
        Redactor r = Make();
        Assert.Equal(@"~\AppData\x failed", r.Clean(@"C:\Users\steve\AppData\x failed"));
        Assert.Equal("~/AppData/x failed", r.Clean("C:/Users/steve/AppData/x failed"));
        Assert.Equal("[user] is at [computer]", r.Clean("steve is at STEVES-PC"));
    }

    [Fact]
    public void Names_are_replaced_as_whole_words_only()
    {
        Redactor r = Make();
        Assert.Equal("[user] and [user] logged in", r.Clean("alice and Bob logged in"));
        Assert.Equal("tell me, ok", new Redactor(null, [], ["me"], null, null, null).Clean("tell me, ok"));   // too short a name would wreck ordinary words
        Assert.Equal("malice, bobcat, stevens", r.Clean("malice, bobcat, stevens"));   // inside other words: untouched
    }

    [Fact]
    public void Passwords_and_tokens_are_removed()
    {
        Redactor r = Make();
        Assert.Equal("login with [secret] failed", r.Clean("login with hunter2-secret failed"));
        Assert.Equal("Authorization: Bearer [token]", r.Clean("Authorization: Bearer abcdEFGH1234.xyz-_"));
        Assert.Equal("https://[credentials]@host/x", r.Clean("https://bob:pa55w0rd@host/x"));
    }

    [Fact]
    public void Email_addresses_and_private_network_addresses_are_removed()
    {
        Redactor r = Make();
        Assert.Equal("mail [email] now", r.Clean("mail someone@example.com now"));
        Assert.Equal("server at [address]:8080", r.Clean("server at 192.168.1.20:8080"));
        Assert.Equal("[address]", r.Clean("10.0.0.5"));
        Assert.Equal("[address]", r.Clean("172.16.4.9"));
    }

    [Fact]
    public void Ordinary_text_and_version_numbers_are_left_alone()
    {
        Redactor r = Make();
        const string text = "RPCS3 exited with code 1 after 4 s on Windows 10.0.26100.9974 (X64); core 1.17.0; 172.40.1.1";
        Assert.Equal(text, r.Clean(text));
    }

    [Fact]
    public void Blank_text_is_null_and_a_redactor_with_nothing_to_hide_changes_nothing()
    {
        Assert.Null(Make().Clean("  "));
        Assert.Null(Make().Clean(null));
        Assert.Equal("hello", new Redactor(null, [], [], null, null, null).Clean("hello"));
    }

    [Fact]
    public void A_short_secret_is_not_used_because_it_would_wreck_ordinary_words()
    {
        Redactor r = new(null, ["ab"], [], null, null, null);
        Assert.Equal("a table and a cab", r.Clean("a table and a cab"));
    }
}
