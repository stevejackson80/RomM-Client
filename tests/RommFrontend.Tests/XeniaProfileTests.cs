using RommFrontend.Core.Emulators;
using RommFrontend.Core.Input;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class XeniaProfileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xprof-" + Guid.NewGuid().ToString("N"));

    public XeniaProfileTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Theory]
    [InlineData("steve", "steve")]
    [InlineData("ijacks", "ijacks")]
    [InlineData("  Retro Fan  ", "Retro Fan")]
    [InlineData("name@example.com", "nameexamplecom")]
    [InlineData("123abc", "abc")]                       // must start with a letter
    [InlineData("averyveryverylonggamertag", "averyveryverylo")]
    [InlineData("", "Player")]
    [InlineData(null, "Player")]
    [InlineData("!!!", "Player")]
    public void Gamertags_follow_the_Xbox_rules(string? input, string expected) =>
        Assert.Equal(expected, XeniaProfile.SanitizeGamertag(input));

    [Fact]
    public void The_account_file_is_the_size_and_shape_Xenia_reads_and_round_trips()
    {
        byte[] file = XeniaProfile.BuildAccountFile("Steve");

        Assert.Equal(404, file.Length);                                 // 16 hash + 8 confounder + 380 account data
        Assert.Equal("Steve", XeniaProfile.ReadGamertag(file));         // decrypts and the hash verifies
        file[100] ^= 0xFF;
        Assert.Null(XeniaProfile.ReadGamertag(file));                   // tampering is detected
    }

    [Fact]
    public void Two_account_files_differ_because_of_the_random_confounder_but_read_the_same()
    {
        byte[] a = XeniaProfile.BuildAccountFile("Steve");
        byte[] b = XeniaProfile.BuildAccountFile("Steve");
        Assert.NotEqual(a, b);
        Assert.Equal(XeniaProfile.ReadGamertag(a), XeniaProfile.ReadGamertag(b));
    }

    [Fact]
    public void A_profile_is_created_in_the_layout_Xenia_Manager_uses_with_an_offline_xuid()
    {
        string xuid = XeniaProfile.EnsureProfile(_root, "Steve");

        Assert.Matches("^E03[0-9A-F]{13}$", xuid);                      // offline XUIDs start 0xE03...
        string account = Path.Combine(_root, xuid, "FFFE07D1", "00010000", xuid, "Account");
        Assert.True(File.Exists(account));
        Assert.Equal("Steve", XeniaProfile.ReadGamertag(File.ReadAllBytes(account)));
    }

    [Fact]
    public void An_existing_profile_is_reused_never_duplicated()
    {
        string first = XeniaProfile.EnsureProfile(_root, "Steve");
        string second = XeniaProfile.EnsureProfile(_root, "Steve");

        Assert.Equal(first, second);
        Assert.Single(Directory.GetDirectories(_root));
        Assert.Equal("Steve", XeniaProfile.ReadGamertag(File.ReadAllBytes(XeniaProfile.AccountPath(_root, first))));
    }

    [Fact]
    public void A_profile_made_by_the_player_in_xenia_is_found()
    {
        string made = Path.Combine(_root, "B13EBABEBABEBABE", "FFFE07D1", "00010000", "B13EBABEBABEBABE");
        Directory.CreateDirectory(made);
        File.WriteAllBytes(Path.Combine(made, "Account"), XeniaProfile.BuildAccountFile("Me"));
        Directory.CreateDirectory(Path.Combine(_root, "0000000000000000"));    // a folder without a profile is ignored

        Assert.Equal("B13EBABEBABEBABE", XeniaProfile.FindExisting(_root));
    }

    private LaunchContext Context(string install, string? player) => new()
    {
        RomPath = "game.iso", InstallDir = install, ExePath = Path.Combine(install, "xenia_canary.exe"),
        PlatformSlug = "xbox360", BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), PlayerName = player,
    };

    [Fact]
    public void Launching_xenia_signs_a_profile_in_so_games_can_save()
    {
        string install = Path.Combine(_root, "xenia");
        Directory.CreateDirectory(install);

        EmulatorCatalog.ById("xenia")!.Configure!(Context(install, "ijacks"));

        string content = Path.Combine(install, "content");
        string xuid = XeniaProfile.FindExisting(content)!;
        string toml = File.ReadAllText(Path.Combine(install, "xenia-canary.config.toml"));
        Assert.Contains("[Profiles]", toml);
        Assert.Contains($"logged_profile_slot_0_xuid = \"{xuid}\"", toml);
        Assert.Equal("ijacks", XeniaProfile.ReadGamertag(File.ReadAllBytes(XeniaProfile.AccountPath(content, xuid))));
    }

    [Fact]
    public void An_empty_login_slot_as_xenia_writes_it_back_is_filled_in()
    {
        string install = Path.Combine(_root, "xenia");
        Directory.CreateDirectory(install);
        // What a real xenia-canary.config.toml looks like after Xenia has run once: a tab and a comment after the empty value.
        File.WriteAllText(Path.Combine(install, "xenia-canary.config.toml"),
            "[Profiles]\nlogged_profile_slot_0_xuid = \"\"                   \t# XUID of the profile to load on boot in slot 0\n");

        EmulatorCatalog.ById("xenia")!.Configure!(Context(install, "ijacks"));

        string xuid = XeniaProfile.FindExisting(Path.Combine(install, "content"))!;
        Assert.Contains($"logged_profile_slot_0_xuid = \"{xuid}\"", File.ReadAllText(Path.Combine(install, "xenia-canary.config.toml")));
    }

    [Fact]
    public void A_login_the_player_chose_is_kept_and_no_second_profile_appears_on_later_launches()
    {
        string install = Path.Combine(_root, "xenia");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "xenia-canary.config.toml"), "[Profiles]\nlogged_profile_slot_0_xuid = \"B13EBABEBABEBABE\"\n");
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;

        xenia.Configure!(Context(install, "ijacks"));
        xenia.Configure!(Context(install, "ijacks"));

        Assert.Contains("logged_profile_slot_0_xuid = \"B13EBABEBABEBABE\"", File.ReadAllText(Path.Combine(install, "xenia-canary.config.toml")));
        Assert.Single(Directory.GetDirectories(Path.Combine(install, "content")));
    }

    [Fact]
    public void Controller_hotkeys_stay_off_because_they_would_toggle_fullscreen_mid_game()
    {
        string install = Path.Combine(_root, "xenia");
        Directory.CreateDirectory(install);
        EmulatorCatalog.ById("xenia")!.Configure!(Context(install, null));
        Assert.Contains("controller_hotkeys = false", File.ReadAllText(Path.Combine(install, "xenia-canary.config.toml")));
    }

    [Fact]
    public void Ini_values_can_be_read_back_ignoring_comments()
    {
        string file = Path.Combine(_root, "a.toml");
        File.WriteAllText(file, "[A]\nx = 5 # note\ny = \"v\"\n[B]\nx = 9\n");
        IniFile ini = new(file);
        Assert.Equal("5", ini.Get("A", "x"));
        Assert.Equal("\"v\"", ini.Get("A", "y"));
        Assert.Equal("9", ini.Get("B", "x"));
        // Xenia rewrites its config as: key = "" <tab># description
        File.WriteAllText(file, "[Profiles]\nslot = \"\"                   \t# XUID of the profile\nname = \"a#b\" # note\n");
        ini = new IniFile(file);
        Assert.Equal("\"\"", ini.Get("Profiles", "slot"));
        Assert.Equal("\"a#b\"", ini.Get("Profiles", "name"));
        Assert.Null(ini.Get("A", "z"));
        Assert.Null(ini.Get("C", "x"));
    }
}

public sealed class QuitComboTests
{
    private static readonly DateTime T = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0x0030, true)]    // Back + Start
    [InlineData(0x0010, false)]   // Start alone
    [InlineData(0x0020, false)]   // Back alone
    [InlineData(0x1030, true)]    // plus A held
    public void Xbox_combo_is_Back_and_Start_together(int buttons, bool expected) => Assert.Equal(expected, QuitCombo.IsXboxCombo((ushort)buttons));

    [Theory]
    [InlineData(0x300u, true)]    // Share + Options
    [InlineData(0x100u, false)]
    [InlineData(0x200u, false)]
    public void PlayStation_combo_is_Share_and_Options_together(uint buttons, bool expected) => Assert.Equal(expected, QuitCombo.IsSonyCombo(buttons));

    [Fact]
    public void Quits_only_after_the_buttons_are_held_long_enough_and_only_once()
    {
        QuitCombo c = new(TimeSpan.FromSeconds(2));
        Assert.False(c.Update(true, T));
        Assert.False(c.Update(true, T.AddSeconds(1.9)));
        Assert.True(c.Update(true, T.AddSeconds(2.0)));
        Assert.False(c.Update(true, T.AddSeconds(3)));          // still held: no repeat
        Assert.False(c.Update(false, T.AddSeconds(4)));
        Assert.False(c.Update(true, T.AddSeconds(5)));          // released and pressed again: the clock restarts
        Assert.True(c.Update(true, T.AddSeconds(7)));
    }

    [Fact]
    public void A_brief_press_during_play_never_quits()
    {
        QuitCombo c = new();
        Assert.False(c.Update(true, T));
        Assert.False(c.Update(true, T.AddMilliseconds(500)));
        Assert.False(c.Update(false, T.AddMilliseconds(600)));
        Assert.False(c.Update(true, T.AddSeconds(10)));         // a fresh press, not a continuation
    }
}
