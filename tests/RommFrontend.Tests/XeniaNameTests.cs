using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for Xenia name.</summary>
public sealed class XeniaNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xname-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();

    public XeniaNameTests() => Directory.CreateDirectory(_root);

    public void Dispose() { _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private string NameOf(string xuid) => XeniaProfile.ReadGamertag(File.ReadAllBytes(XeniaProfile.AccountPath(_root, xuid)))!;

    [Fact]
    public void An_api_key_login_gets_its_name_from_the_server()
    {
        AppSettings s = new() { Username = "" };
        Assert.Equal("", s.PlayerName);
        s.ServerUser = "ijacks";
        Assert.Equal("ijacks", s.PlayerName);
        s.Gamertag = "iJacks";                       // an explicit choice wins
        Assert.Equal("iJacks", s.PlayerName);
    }

    [Fact]
    public async Task The_server_reports_which_account_an_api_key_belongs_to()
    {
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            Assert.Equal("ijacks", await client.GetCurrentUsernameAsync());
        }
    }

    [Fact]
    public async Task A_server_that_wont_say_gives_no_name_rather_than_an_error()
    {
        using (RommApiClient client = new("http://127.0.0.1:9", "u", "p", false))
        {
            Assert.Null(await client.GetCurrentUsernameAsync());
        }
    }

    [Fact]
    public void The_Player_placeholder_from_an_earlier_version_becomes_the_real_name()
    {
        // An old profile: made with the fallback name, with no note beside it.
        string xuid = XeniaProfile.EnsureProfile(_root, "");
        File.Delete(Path.Combine(_root, xuid, ".romm-gamertag"));
        Assert.Equal("Player", NameOf(xuid));

        XeniaProfile.EnsureProfile(_root, "ijacks");

        Assert.Equal("ijacks", NameOf(xuid));
    }

    [Fact]
    public void Changing_the_wanted_name_renames_a_profile_this_app_made()
    {
        string xuid = XeniaProfile.EnsureProfile(_root, "ijacks");
        XeniaProfile.EnsureProfile(_root, "iJacks");
        Assert.Equal("iJacks", NameOf(xuid));
    }

    [Fact]
    public void A_name_the_player_chose_in_xenia_is_never_overwritten()
    {
        string xuid = XeniaProfile.EnsureProfile(_root, "ijacks");
        File.WriteAllBytes(XeniaProfile.AccountPath(_root, xuid), XeniaProfile.BuildAccountFile("MyOwnTag"));   // renamed in Xenia

        XeniaProfile.EnsureProfile(_root, "ijacks2");

        Assert.Equal("MyOwnTag", NameOf(xuid));
    }

    [Fact]
    public void With_no_real_name_known_the_existing_name_is_left_alone()
    {
        string xuid = XeniaProfile.EnsureProfile(_root, "iJacks");
        XeniaProfile.EnsureProfile(_root, "");          // offline and nothing saved
        Assert.Equal("iJacks", NameOf(xuid));
    }

    [Fact]
    public void Renaming_keeps_the_rest_of_the_account_and_stays_valid()
    {
        byte[] original = XeniaProfile.BuildAccountFile("Player");
        byte[] renamed = XeniaProfile.WithGamertag(original, "iJacks");

        Assert.Equal(original.Length, renamed.Length);
        Assert.Equal("iJacks", XeniaProfile.ReadGamertag(renamed));
    }
}
