using RommFrontend.Core;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for account.</summary>
public sealed class AccountTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-accounts-" + Guid.NewGuid().ToString("N"));
    private string OriginalFile => Path.Combine(_root, "settings.json");

    public AccountTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private void WriteLegacySettings(string url = "http://romm.local:8080", string user = "alice")
    {
        AppSettings s = new() { ServerUrl = url, Username = user, Fullscreen = false };
        s.SetSecret("pw");
        new SettingsStore(OriginalFile).Save(s);
    }

    private AppServices Open(string? account = null) => AppServices.CreateAt(_root, OriginalFile, account);

    [Fact]
    public void An_existing_install_becomes_the_original_account_with_its_data_where_it_was()
    {
        WriteLegacySettings();
        File.WriteAllText(Path.Combine(_root, "library.json"), "{}");

        AppServices svc = Open();

        AccountEntry account = Assert.Single(svc.Accounts.Accounts);
        Assert.True(account.IsOriginal);
        Assert.Equal("alice", account.Username);
        Assert.Same(account, svc.ActiveAccount);
        Assert.Equal(_root, svc.Paths.Root);                       // nothing moved
        Assert.Equal(_root, svc.Paths.ServerRoot);
        Assert.Equal(Path.Combine(_root, "emulators"), svc.Paths.Emulators);
        Assert.True(svc.Settings.IsConfigured);
    }

    [Fact]
    public void Nothing_is_set_up_until_someone_signs_in()
    {
        AppServices svc = Open();
        Assert.Empty(svc.Accounts.Accounts);
        Assert.Null(svc.ActiveAccount);
        Assert.False(svc.Settings.IsConfigured);

        svc.Settings.ServerUrl = "http://romm.local:8080";
        svc.Settings.Username = "alice";
        svc.Settings.SetSecret("pw");
        AccountEntry entry = svc.RegisterSignIn();
        svc.SaveSettings();

        Assert.True(entry.IsOriginal);   // the first account keeps the usual files
        Assert.Single(Open().Accounts.Accounts);
    }

    [Fact]
    public void A_new_account_gets_its_own_folder_but_shares_the_emulators_and_its_servers_downloads()
    {
        WriteLegacySettings();
        AppServices svc = Open();

        AccountEntry sameServer = svc.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);
        AccountEntry otherServer = svc.AddAccount("http://other.example:9000", "carol", "pw3", isToken: false);

        AppPaths bob = svc.Accounts.PathsFor(sameServer);
        AppPaths carol = svc.Accounts.PathsFor(otherServer);
        Assert.Equal(Path.Combine(_root, "accounts", sameServer.Id), bob.Root);
        Assert.Equal(_root, bob.ServerRoot);                          // the same server: games are downloaded once
        Assert.NotEqual(_root, carol.ServerRoot);                     // another server: its own downloads
        Assert.Equal(Path.Combine(_root, "emulators"), bob.Emulators);
        Assert.Equal(bob.Emulators, carol.Emulators);
        Assert.NotEqual(svc.Paths.Root, bob.Root);
    }

    [Fact]
    public void Opening_another_account_gives_its_own_settings_and_sign_in_but_the_same_window_choice()
    {
        WriteLegacySettings();
        AppServices svc = Open();
        svc.Settings.AutoplaySoundtrack = false;
        svc.SaveSettings();
        AccountEntry bob = svc.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);

        AppServices other = Open(bob.Id);

        Assert.Equal("bob", other.Settings.Username);
        Assert.Equal("pw2", other.Settings.GetSecret());
        Assert.True(other.Settings.AutoplaySoundtrack);   // its own, not alice's
        Assert.False(other.Settings.Fullscreen);          // the window choice is shared
        Assert.Equal(bob.Id, Open().ActiveAccount!.Id);   // and it is the one opened next time
    }

    [Fact]
    public void Adding_the_same_user_again_does_not_make_a_second_account()
    {
        WriteLegacySettings();
        AppServices svc = Open();

        svc.AddAccount("http://romm.local:8080/", "ALICE", "pw", isToken: false);

        Assert.Single(svc.Accounts.Accounts);
    }

    [Fact]
    public void Only_the_accounts_own_password_proves_its_owner()
    {
        WriteLegacySettings();   // alice, password "pw" (the original account)
        AppServices svc = Open();
        AccountEntry alice = svc.Accounts.Original!;
        AccountEntry bob = svc.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);
        AccountEntry carol = svc.AddAccount("http://romm.local:8080", "carol", "tok-123", isToken: true);

        Assert.True(svc.OwnerProved(alice, "pw"));
        Assert.False(svc.OwnerProved(alice, "pw2"));
        Assert.False(svc.OwnerProved(alice, ""));
        Assert.True(svc.OwnerProved(bob, "pw2"));
        Assert.False(svc.OwnerProved(bob, "pw"));       // someone else's password does not do
        Assert.False(svc.OwnerProved(bob, "PW2"));      // exact, not case-insensitive
        Assert.False(svc.OwnerProved(bob, "pw2 "));
        Assert.True(svc.OwnerProved(carol, "tok-123"));

        Assert.Equal((true, false), svc.AccountSecretInfo(bob));
        Assert.Equal((true, true), svc.AccountSecretInfo(carol));   // asked for as an API token
    }

    [Fact]
    public void An_account_with_nothing_saved_to_check_can_be_removed_without_a_password()
    {
        WriteLegacySettings();
        AppServices svc = Open();
        AccountEntry bob = svc.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);
        string file = svc.Accounts.SettingsFile(bob, OriginalFile);
        AppSettings s = new SettingsStore(file).Load();
        s.ProtectedSecret = null;
        new SettingsStore(file).Save(s);

        Assert.False(svc.AccountSecretInfo(bob).CanCheck);
        Assert.True(svc.OwnerProved(bob, "anything"));
    }

    [Fact]
    public void Removing_an_account_deletes_its_own_data_and_nothing_shared()
    {
        WriteLegacySettings();
        AppServices svc = Open();
        AccountEntry bob = svc.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);
        string bobRoot = svc.Accounts.AccountRoot(bob);
        File.WriteAllText(Path.Combine(bobRoot, "history.json"), "[]");
        Directory.CreateDirectory(Path.Combine(_root, "emulators", "retroarch"));
        Directory.CreateDirectory(Path.Combine(_root, "cache", "roms"));

        svc.RemoveAccount(bob.Id);

        Assert.False(Directory.Exists(bobRoot));
        Assert.True(Directory.Exists(Path.Combine(_root, "emulators", "retroarch")));
        Assert.True(Directory.Exists(Path.Combine(_root, "cache", "roms")));
        Assert.Single(svc.Accounts.Accounts);
    }

    [Fact]
    public void Removing_the_original_account_deletes_only_its_own_files_from_the_main_folder()
    {
        WriteLegacySettings();
        AppServices svc = Open();
        File.WriteAllText(Path.Combine(_root, "library.json"), "{}");
        Directory.CreateDirectory(Path.Combine(_root, "saves", "retroarch"));
        Directory.CreateDirectory(Path.Combine(_root, "emulators", "dolphin"));
        Directory.CreateDirectory(Path.Combine(_root, "cache", "roms"));

        svc.RemoveAccount(svc.ActiveAccount!.Id);

        Assert.False(File.Exists(Path.Combine(_root, "library.json")));
        Assert.False(File.Exists(OriginalFile));
        Assert.False(Directory.Exists(Path.Combine(_root, "saves")));
        Assert.True(Directory.Exists(Path.Combine(_root, "emulators", "dolphin")));
        Assert.True(Directory.Exists(Path.Combine(_root, "cache", "roms")));
        Assert.Empty(svc.Accounts.Accounts);
    }

    // ------------------------------------------------------------------ emulator saves in a shared folder

    private string DolphinCard => Path.Combine(_root, "emulators", "dolphin", "User", "GC", "card.raw");

    private SaveItem Card => new("autosave", SaveKind.Save, DolphinCard, "dolphin");

    private void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void A_shared_emulator_save_follows_the_account_that_plays()
    {
        WriteLegacySettings();
        AppServices alice = Open();
        string aliceId = alice.ActiveAccount!.Id;
        AccountEntry bobEntry = alice.AddAccount("http://romm.local:8080", "bob", "pw2", isToken: false);
        AppServices bob = Open(bobEntry.Id);
        Write(DolphinCard, "alice's progress");   // made before accounts existed, so alice's

        Assert.Equal(1, bob.SaveGuard.Claim([Card]));            // bob plays: alice's save is set aside
        Assert.False(File.Exists(DolphinCard));
        Write(DolphinCard, "bob's progress");

        Assert.Equal(2, Open(aliceId).SaveGuard.Claim([Card]));         // alice plays again: bob's is set aside, hers is back
        Assert.Equal("alice's progress", File.ReadAllText(DolphinCard));

        bob.SaveGuard.Claim([Card]);                             // and bob gets his own back
        Assert.Equal("bob's progress", File.ReadAllText(DolphinCard));
    }

    [Fact]
    public void A_save_inside_an_accounts_own_folder_is_not_touched()
    {
        WriteLegacySettings();
        AppServices alice = Open();
        SaveItem own = new("autosave", SaveKind.Save, Path.Combine(_root, "saves", "retroarch", "7", "Game.srm"), "retroarch-x");
        Write(own.LocalPath, "kept");

        Assert.Equal(0, alice.SaveGuard.Claim([own]));
        Assert.Equal("kept", File.ReadAllText(own.LocalPath));
    }

    [Fact]
    public void One_account_playing_alone_never_has_anything_set_aside()
    {
        WriteLegacySettings();
        AppServices alice = Open();
        Write(DolphinCard, "progress");

        Assert.Equal(0, alice.SaveGuard.Claim([Card]));
        Assert.Equal(0, alice.SaveGuard.Claim([Card]));
        Assert.Equal("progress", File.ReadAllText(DolphinCard));
    }
}
