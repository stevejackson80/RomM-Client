using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Saves;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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

public sealed class SaveSyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-savesync-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();
    private readonly AppPaths _paths;
    private readonly RommApiClient _client;
    private RommApiClient? _active;
    private const int Rom = 170;

    public SaveSyncTests()
    {
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _client = new RommApiClient(_server.Url, "u", "p", false);
        _active = _client;
    }

    public void Dispose() { _client.Dispose(); _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    private SaveSyncService Service() => new(_paths, () => _active, () => "dev-1");

    private string Srm => Path.Combine(_root, "work", "Road Rash.srm");
    private string StateFile => Path.Combine(_root, "work", "Road Rash.state.auto");

    private SaveItem SaveItem_ => new("autosave", SaveKind.Save, Srm, "retroarch", "genesis_plus_gx_libretro");
    private SaveItem StateItem => new("autostate", SaveKind.State, StateFile, "retroarch", "genesis_plus_gx_libretro");

    private void WriteLocal(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static SaveStatus Only(SaveCheck c, SaveKind kind) => c.Items.Single(i => i.Item.Kind == kind);

    [Fact]
    public async Task A_new_local_save_is_uploaded_once_and_then_left_alone()
    {
        SaveSyncService svc = Service();
        WriteLocal(Srm, "battery save v1");
        IReadOnlyList<SaveItem> items = [SaveItem_];

        Assert.Equal(1, await svc.PushChangesAsync(Rom, items, default));
        Assert.Single(_server.Saves);
        Assert.Equal("Road Rash.srm", _server.Saves[0].FileName);
        Assert.Equal("autosave", _server.Saves[0].Slot);
        Assert.Equal("retroarch", _server.Saves[0].Emulator);
        Assert.Equal("battery save v1", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));

        Assert.Equal(0, await svc.PushChangesAsync(Rom, items, default));      // nothing changed
        Assert.Equal(1, _server.SaveUploads);
        Assert.Equal(0, _server.SaveUpdates);
    }

    [Fact]
    public async Task A_changed_save_replaces_the_servers_copy_in_place()
    {
        SaveSyncService svc = Service();
        WriteLocal(Srm, "v1");
        await svc.PushChangesAsync(Rom, [SaveItem_], default);

        WriteLocal(Srm, "v2 with more progress");
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [SaveItem_], default));

        Assert.Single(_server.Saves);
        Assert.Equal(1, _server.SaveUpdates);
        Assert.Equal("v2 with more progress", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));
    }

    [Fact]
    public async Task A_save_on_the_server_but_not_here_is_offered_and_downloaded_on_request()
    {
        SaveSyncService other = Service();
        WriteLocal(Srm, "from the laptop");
        await other.PushChangesAsync(Rom, [SaveItem_], default);
        File.Delete(Srm);

        SaveSyncService svc = new(new AppPaths(Path.Combine(_root, "second")), () => _active, () => "dev-2");
        SaveCheck check = await svc.InspectAsync(Rom, [SaveItem_], default);

        Assert.True(check.Online);
        Assert.Equal(SaveAction.Download, Only(check, SaveKind.Save).Action);
        Assert.Single(check.NeedingChoice);

        await svc.DownloadAsync(Rom, Only(check, SaveKind.Save), default);

        Assert.Equal("from the laptop", File.ReadAllText(Srm));
        Assert.Equal(SaveAction.None, Only(await svc.InspectAsync(Rom, [SaveItem_], default), SaveKind.Save).Action);   // now in step
    }

    [Fact]
    public async Task Two_different_saves_that_were_never_compared_ask_the_player()
    {
        WriteLocal(Srm, "server version");
        await Service().PushChangesAsync(Rom, [SaveItem_], default);

        SaveSyncService second = new(new AppPaths(Path.Combine(_root, "second")), () => _active, () => "dev-2");
        WriteLocal(Srm, "my own different version");
        SaveCheck check = await second.InspectAsync(Rom, [SaveItem_], default);

        Assert.Equal(SaveAction.Conflict, Only(check, SaveKind.Save).Action);
        Assert.Single(check.NeedingChoice);
    }

    [Fact]
    public async Task Downloading_over_a_local_save_keeps_a_backup_of_it()
    {
        WriteLocal(Srm, "server version");
        await Service().PushChangesAsync(Rom, [SaveItem_], default);

        SaveSyncService second = new(new AppPaths(Path.Combine(_root, "second")), () => _active, () => "dev-2");
        WriteLocal(Srm, "precious local progress");
        SaveCheck check = await second.InspectAsync(Rom, [SaveItem_], default);
        await second.DownloadAsync(Rom, Only(check, SaveKind.Save), default);

        Assert.Equal("server version", File.ReadAllText(Srm));
        string[] backups = Directory.GetFiles(second.BackupRoot, "*", SearchOption.AllDirectories);
        Assert.Single(backups);
        Assert.Equal("precious local progress", File.ReadAllText(backups[0]));
    }

    [Fact]
    public async Task Start_fresh_removes_the_local_save_keeps_a_backup_and_the_next_save_replaces_the_servers()
    {
        SaveSyncService svc = Service();
        WriteLocal(Srm, "old progress");
        await svc.PushChangesAsync(Rom, [SaveItem_], default);

        SaveCheck check = await svc.InspectAsync(Rom, [SaveItem_], default);
        svc.StartFresh(Rom, Only(check, SaveKind.Save));

        Assert.False(File.Exists(Srm));                                                       // a new game starts with nothing
        Assert.Single(Directory.GetFiles(svc.BackupRoot, "*", SearchOption.AllDirectories)); // but the old one is safe
        Assert.Equal("old progress", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));   // the server is untouched until play happens

        WriteLocal(Srm, "brand new game");                                                    // the player plays and quits
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [SaveItem_], default));

        Assert.Single(_server.Saves);
        Assert.Equal("brand new game", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));
    }

    [Fact]
    public async Task Start_fresh_without_playing_never_wipes_the_server()
    {
        SaveSyncService svc = Service();
        WriteLocal(Srm, "old progress");
        await svc.PushChangesAsync(Rom, [SaveItem_], default);
        svc.StartFresh(Rom, Only(await svc.InspectAsync(Rom, [SaveItem_], default), SaveKind.Save));

        Assert.Equal(0, await svc.PushChangesAsync(Rom, [SaveItem_], default));               // quit straight away: no save exists
        Assert.Equal("old progress", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));
    }

    [Fact]
    public async Task Keeping_this_computers_save_replaces_the_servers_at_the_next_sync()
    {
        WriteLocal(Srm, "server version");
        await Service().PushChangesAsync(Rom, [SaveItem_], default);

        SaveSyncService second = new(new AppPaths(Path.Combine(_root, "second")), () => _active, () => "dev-2");
        WriteLocal(Srm, "my version");
        second.KeepLocal(Rom, Only(await second.InspectAsync(Rom, [SaveItem_], default), SaveKind.Save));

        Assert.Equal(1, await second.PushChangesAsync(Rom, [SaveItem_], default));
        Assert.Equal("my version", System.Text.Encoding.UTF8.GetString(_server.Saves[0].Bytes));
    }

    [Fact]
    public async Task Offline_play_is_remembered_and_sent_when_the_server_is_back()
    {
        SaveSyncService svc = Service();
        WriteLocal(Srm, "played offline");
        _active = null;                                                    // no connection

        Assert.Equal(0, await svc.PushChangesAsync(Rom, [SaveItem_], default));
        Assert.Equal(1, svc.PendingCount);
        Assert.Empty(_server.Saves);

        _active = _client;                                                 // back online
        SaveSyncService again = Service();                                             // even after a restart
        Assert.Equal(1, again.PendingCount);
        Assert.Equal(1, await again.PushPendingAsync(default));

        Assert.Single(_server.Saves);
        Assert.Equal(0, again.PendingCount);
    }

    [Fact]
    public async Task An_unreachable_server_is_treated_as_offline_not_as_an_empty_server()
    {
        using (RommApiClient dead = new("http://127.0.0.1:9", "u", "p", false))
        {
            _active = dead;
            WriteLocal(Srm, "x");

            SaveCheck check = await Service().InspectAsync(Rom, [SaveItem_], default);

            Assert.False(check.Online);
            Assert.Empty(check.NeedingChoice);
            Assert.Equal(SaveAction.None, check.Items[0].Action);              // not "upload": the server just couldn't be asked
        }
    }

    [Fact]
    public async Task Save_states_travel_the_same_way_through_the_states_api()
    {
        SaveSyncService svc = Service();
        WriteLocal(StateFile, "state v1");
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [StateItem], default));
        Assert.Single(_server.States);
        Assert.Equal("Road Rash.state.auto", _server.States[0].FileName);

        WriteLocal(StateFile, "state v2");
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [StateItem], default));
        Assert.Single(_server.States);
        Assert.Equal(1, _server.StateUpdates);

        File.Delete(StateFile);
        SaveCheck check = await svc.InspectAsync(Rom, [StateItem], default);
        Assert.Equal(SaveAction.Download, check.Items[0].Action);
        await svc.DownloadAsync(Rom, check.Items[0], default);
        Assert.Equal("state v2", File.ReadAllText(StateFile));
    }

    [Fact]
    public async Task A_state_that_was_just_uploaded_is_in_step_when_looked_at_again()
    {
        // Regression: the upload response and the later listing report the same time to different precision.
        SaveSyncService svc = Service();
        WriteLocal(StateFile, "resume point");
        await svc.PushChangesAsync(Rom, [StateItem], default);

        SaveCheck check = await Service().InspectAsync(Rom, [StateItem], default);   // e.g. the next time the game is launched

        Assert.Equal(SaveAction.None, check.Items[0].Action);
        Assert.Empty(check.NeedingChoice);                                     // so the player is not asked anything
    }

    [Fact]
    public async Task Progress_filed_under_the_old_retroarch_name_is_still_found_for_the_usual_core()
    {
        WriteLocal(StateFile, "filed by an older version");
        await Service().PushChangesAsync(Rom, [StateItem], default);          // StateItem is filed as plain "retroarch"
        SaveItem named = new("autostate", SaveKind.State, StateFile, "retroarch-genesis_plus_gx", "genesis_plus_gx_libretro", LegacyEmulator: "retroarch");

        SaveCheck check = await Service().InspectAsync(Rom, [named], default);

        Assert.NotNull(check.Items[0].Server);
        Assert.Equal(SaveAction.None, check.Items[0].Action);                  // the same file: nothing to ask
    }

    [Fact]
    public async Task A_resume_point_from_another_emulator_is_not_offered_as_this_ones()
    {
        // The same file name under a different RetroArch core: it cannot be loaded, so it must not be offered or downloaded.
        WriteLocal(StateFile, "made with Genesis Plus GX");
        await Service().PushChangesAsync(Rom, [StateItem], default);
        File.Delete(StateFile);

        SaveItem other = new("autostate", SaveKind.State, StateFile, "retroarch-blastem", "blastem_libretro");
        SaveCheck check = await Service().InspectAsync(Rom, [other], default);

        Assert.Null(check.Items[0].Server);
        Assert.Empty(check.NeedingChoice);
    }

    [Fact]
    public async Task A_state_filed_under_the_old_name_is_found_and_the_next_upload_moves_it_to_RomMs_name()
    {
        // Filed by an earlier version as "retroarch-genesis_plus_gx"; RomM's web player files it as "genesis_plus_gx".
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 40, RomId = Rom, FileName = "Road Rash.state.auto", Emulator = "retroarch-genesis_plus_gx", Bytes = [1, 2, 3], Updated = DateTime.UtcNow.AddHours(-1) });
        SaveItem item = new("autostate", SaveKind.State, StateFile, "genesis_plus_gx", "genesis_plus_gx_libretro", LegacyEmulator: "retroarch", FormerEmulator: "retroarch-genesis_plus_gx");
        WriteLocal(StateFile, "a new resume point");

        SaveSyncService svc = Service();
        SaveCheck check = await svc.InspectAsync(Rom, [item], default);
        Assert.NotNull(check.Items[0].Server);                                   // still recognised under the old name
        Assert.Equal("retroarch-genesis_plus_gx", check.Items[0].Server!.Emulator);

        await svc.UploadAsync(Rom, check.Items[0], default);

        FakeRommServer.StoredAsset row = Assert.Single(_server.States);
        Assert.Equal(40, row.Id);                                                // moved, not duplicated
        Assert.Equal("genesis_plus_gx", row.Emulator);
        Assert.Equal("a new resume point", System.Text.Encoding.UTF8.GetString(row.Bytes));
        Assert.Equal(0, _server.StateUpdates);                                   // it was filed again under the right name, not updated in place
    }

    // ---- states named the way RomM's own player names them: "<game> [yyyy-MM-dd HH-mm-ss-fff].state"

    private static readonly System.Text.RegularExpressions.Regex RommStateName = new(@"^Road Rash \[\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}-\d{3}\]\.state$");

    private SaveItem DatedState => new("autostate", SaveKind.State, StateFile, "genesis_plus_gx", "genesis_plus_gx_libretro", LegacyEmulator: "retroarch", FormerEmulator: "retroarch-genesis_plus_gx", ServerBaseName: "Road Rash");

    [Fact]
    public void A_state_is_named_after_the_game_and_the_time_it_was_written_as_RomM_names_them()
    {
        WriteLocal(StateFile, "state");
        File.SetLastWriteTime(StateFile, new DateTime(2026, 11, 21, 14, 52, 58, 14));
        Assert.Equal("Road Rash [2026-11-21 14-52-58-014].state", DatedState.ServerFileName);
        Assert.Equal("Road Rash.state.auto", StateItem.ServerFileName);   // an item with no game name keeps this computer's file name
        Assert.Equal("Road Rash.srm", SaveItem_.ServerFileName);            // saves are named after the game already, as RomM names them
    }

    [Fact]
    public async Task The_first_upload_files_a_new_dated_state_and_later_ones_update_it_in_place_and_rename_it()
    {
        WriteLocal(StateFile, "first");
        File.SetLastWriteTime(StateFile, new DateTime(2026, 11, 21, 10, 0, 0, 1));
        SaveSyncService svc = Service();
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [DatedState], default));
        FakeRommServer.StoredAsset row = Assert.Single(_server.States);
        Assert.Matches(RommStateName, row.FileName);
        Assert.Equal("genesis_plus_gx", row.Emulator);

        WriteLocal(StateFile, "second");
        File.SetLastWriteTime(StateFile, new DateTime(2026, 11, 21, 11, 30, 0, 2));
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [DatedState], default));

        row = Assert.Single(_server.States);                                    // one resume point per game: updated, not added to
        Assert.Equal("second", System.Text.Encoding.UTF8.GetString(row.Bytes));
        Assert.Equal("Road Rash [2026-11-21 11-30-00-002].state", row.FileName);  // and named for when it was written
        Assert.Equal(1, _server.StateUpdates);
        Assert.Equal(1, _server.StateRenames);
    }

    [Fact]
    public async Task The_newest_state_of_this_core_is_the_resume_point_whatever_it_is_called_and_whoever_saved_it()
    {
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 50, RomId = Rom, FileName = "Road Rash.state.auto", Emulator = "retroarch-genesis_plus_gx", Bytes = [1], Updated = DateTime.UtcNow.AddHours(-3) });
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 51, RomId = Rom, FileName = "Road Rash [2026-11-21 09-00-00-000].state", Emulator = "genesis_plus_gx", Bytes = [2], Updated = DateTime.UtcNow.AddHours(-1) });
        _server.States.Add(new FakeRommServer.StoredAsset { Id = 52, RomId = Rom, FileName = "Road Rash [2026-11-21 13-00-00-000].state", Emulator = "picodrive", Bytes = [3], Updated = DateTime.UtcNow });   // another core's: not this one's
        SaveCheck check = await Service().InspectAsync(Rom, [DatedState], default);
        Assert.Equal(51, check.Items[0].Server!.Id);
    }

    [Fact]
    public async Task A_state_somebody_else_saved_is_never_written_over_a_new_one_goes_up_beside_it()
    {
        WriteLocal(StateFile, "mine");
        FakeRommServer.StoredAsset web = new() { Id = 60, RomId = Rom, FileName = "Road Rash [2026-11-21 09-00-00-000].state", Emulator = "genesis_plus_gx", Bytes = [9, 9], Updated = DateTime.UtcNow };
        _server.States.Add(web);
        SaveSyncService svc = Service();
        SaveItem item = DatedState;
        ServerCopy webCopy = new(60, "s", null, DateTimeOffset.UtcNow, 2, null, "genesis_plus_gx", web.FileName);

        await svc.UploadAsync(Rom, new SaveStatus(item, SaveSyncService.Describe(item), webCopy, SaveAction.Upload), default);   // no record says this one is ours

        Assert.Equal(2, _server.States.Count);
        Assert.Equal(new byte[] { 9, 9 }, _server.States.Single(s => s.Id == 60).Bytes);                                         // the web player's state is untouched
        Assert.Equal(0, _server.StateUpdates);
        Assert.Matches(RommStateName, _server.States.Single(s => s.Id != 60).FileName);
    }

    [Fact]
    public async Task An_old_state_filed_under_the_old_name_and_label_is_updated_moved_and_renamed_in_one_upload()
    {
        // What earlier versions filed: "Road Rash.state.auto" under "retroarch-genesis_plus_gx" (this computer's record points at it).
        WriteLocal(StateFile, "old");
        SaveSyncService svc = Service();
        SaveItem old = new("autostate", SaveKind.State, StateFile, "retroarch-genesis_plus_gx", "genesis_plus_gx_libretro", LegacyEmulator: "retroarch");
        await svc.PushChangesAsync(Rom, [old], default);
        FakeRommServer.StoredAsset row = Assert.Single(_server.States);
        Assert.Equal("Road Rash.state.auto", row.FileName);

        WriteLocal(StateFile, "newer");
        File.SetLastWriteTime(StateFile, new DateTime(2026, 11, 21, 12, 0, 0, 3));
        await svc.PushChangesAsync(Rom, [DatedState], default);

        row = Assert.Single(_server.States);                                     // the same row, not a copy
        Assert.Equal("genesis_plus_gx", row.Emulator);
        Assert.Equal("Road Rash [2026-11-21 12-00-00-003].state", row.FileName);
        Assert.Equal("newer", System.Text.Encoding.UTF8.GetString(row.Bytes));
    }

    [Fact]
    public async Task A_folder_save_travels_as_a_zip_and_comes_back_as_a_folder()
    {
        string folder = Path.Combine(_root, "work", "SAVEDATA", "ULUS10041");
        WriteLocal(Path.Combine(folder, "DATA.BIN"), "game data");
        WriteLocal(Path.Combine(folder, "PARAM.SFO"), "params");
        SaveItem item = new("autosave", SaveKind.Save, folder, "ppsspp", IsFolder: true);

        SaveSyncService svc = Service();
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [item], default));
        Assert.Equal("ULUS10041.zip", _server.Saves[0].FileName);

        Directory.Delete(folder, true);
        SaveCheck check = await svc.InspectAsync(Rom, [item], default);
        await svc.DownloadAsync(Rom, check.Items[0], default);

        Assert.Equal("game data", File.ReadAllText(Path.Combine(folder, "DATA.BIN")));
        Assert.Equal("params", File.ReadAllText(Path.Combine(folder, "PARAM.SFO")));
        Assert.Equal(SaveAction.None, (await svc.InspectAsync(Rom, [item], default)).Items[0].Action);
    }

    [Fact]
    public async Task A_wii_save_folder_with_its_data_subfolder_round_trips_through_the_server()
    {
        // Dolphin's Wii save: User/Wii/title/00010000/<id in hex>/data/..., found from the game's disc.
        string disc = Path.Combine(_root, "work", "wii.iso");
        Directory.CreateDirectory(Path.GetDirectoryName(disc)!);
        byte[] header = new byte[0x100];
        System.Text.Encoding.ASCII.GetBytes("RMGE01").CopyTo(header, 0);
        File.WriteAllBytes(disc, header);
        LaunchContext ctx = new()
        {
            RomPath = disc, InstallDir = Path.Combine(_root, "work", "dolphin"), ExePath = "x", PlatformSlug = "wii", BiosFiles = [],
            Paths = new RommFrontend.Core.Storage.AppPaths(Path.Combine(_root, "work")), RomId = 1,
        };
        SaveItem item = Assert.Single(RommFrontend.Core.Emulators.DolphinSaves.Items(ctx));
        WriteLocal(Path.Combine(item.LocalPath, "data", "RMGE.dat"), "wii progress");
        WriteLocal(Path.Combine(item.LocalPath, "data", "banner.bin"), "banner");

        SaveSyncService svc = Service();
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [item], default));
        Assert.Equal("524d4745.zip", _server.Saves[0].FileName);

        Directory.Delete(item.LocalPath, true);
        await svc.DownloadAsync(Rom, (await svc.InspectAsync(Rom, [item], default)).Items[0], default);

        Assert.Equal("wii progress", File.ReadAllText(Path.Combine(item.LocalPath, "data", "RMGE.dat")));
        Assert.Equal("banner", File.ReadAllText(Path.Combine(item.LocalPath, "data", "banner.bin")));
    }

    [Fact]
    public async Task A_wii_u_save_travels_as_a_zip_of_its_title_folders_and_comes_back_the_same()
    {
        // Cemu: portable/mlc01/usr/save/00050000/<title>/{user,meta}, staged into the game's own store and synced from there.
        LaunchContext ctx = new()
        {
            RomPath = "Game.wua", InstallDir = Path.Combine(_root, "work", "cemu"), ExePath = "x", PlatformSlug = "wiiu", BiosFiles = [],
            Paths = new RommFrontend.Core.Storage.AppPaths(Path.Combine(_root, "work")), RomId = 1,
        };
        string title = Path.Combine(RommFrontend.Core.Emulators.CemuSaves.SaveRoot(ctx), "101c9400");
        WriteLocal(Path.Combine(title, "user", "80000001", "game_data.sav"), "wii u progress");
        WriteLocal(Path.Combine(title, "meta", "saveinfo.xml"), "<info/>");
        RommFrontend.Core.Emulators.CemuSaves.Capture(ctx, DateTime.Now.AddMinutes(-1));
        SaveItem item = Assert.Single(RommFrontend.Core.Emulators.CemuSaves.Items(ctx));

        SaveSyncService svc = Service();
        Assert.Equal(1, await svc.PushChangesAsync(Rom, [item], default));
        Assert.Equal("WiiUSave.zip", _server.Saves[0].FileName);

        // a different computer: nothing local, the store and Cemu's own folder are empty
        Directory.Delete(item.LocalPath, true);
        Directory.Delete(title, true);
        await svc.DownloadAsync(Rom, (await svc.InspectAsync(Rom, [item], default)).Items[0], default);
        RommFrontend.Core.Emulators.CemuSaves.Restore(ctx);

        Assert.Equal("wii u progress", File.ReadAllText(Path.Combine(title, "user", "80000001", "game_data.sav")));
        Assert.Equal("<info/>", File.ReadAllText(Path.Combine(title, "meta", "saveinfo.xml")));
    }

    [Fact]
    public async Task Discarding_a_stale_resume_point_keeps_a_backup()
    {
        SaveSyncService svc = Service();
        WriteLocal(StateFile, "stale state");
        SaveStatus status = new(StateItem, SaveSyncService.Describe(StateItem), null, SaveAction.None);

        svc.DiscardLocal(Rom, status);

        Assert.False(File.Exists(StateFile));
        Assert.Single(Directory.GetFiles(svc.BackupRoot, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Only_the_newest_backups_are_kept()
    {
        SaveSyncService svc = Service();
        for (int i = 0; i < 8; i++)
        {
            WriteLocal(Srm, "v" + i);
            svc.DiscardLocal(Rom, new SaveStatus(SaveItem_, null, null, SaveAction.None));
            await Task.Delay(5);
        }
        Assert.Equal(5, Directory.GetDirectories(Path.Combine(svc.BackupRoot, Rom.ToString())).Length);
    }

    // ---------------- RetroArch ----------------

    private LaunchContext Context(string install, string rom, int romId) => new()
    {
        RomPath = rom, InstallDir = install, ExePath = Path.Combine(install, "retroarch.exe"), PlatformSlug = "gba",
        CorePath = Path.Combine(install, "cores", "mgba_libretro.dll"), BiosFiles = [], Paths = _paths, RomId = romId,
    };

    [Fact]
    public void RetroArch_keeps_each_games_saves_in_its_own_folder_where_the_sync_looks()
    {
        string install = Path.Combine(_root, "ra");
        Directory.CreateDirectory(install);
        LaunchContext ctx = Context(install, Path.Combine(_root, "cache", "Pokemon Emerald Version.gba"), 121);

        EmulatorCatalog.RetroArch.Configure!(ctx);
        IReadOnlyList<SaveItem> items = EmulatorCatalog.RetroArch.SaveItems!(ctx);

        Assert.Equal(2, items.Count);
        SaveItem save = items.Single(i => i.Kind == SaveKind.Save);
        SaveItem state = items.Single(i => i.Kind == SaveKind.State);
        Assert.Equal(Path.Combine(_root, "saves", "retroarch", "121", "Pokemon Emerald Version.srm"), save.LocalPath);
        Assert.Equal(Path.Combine(_root, "states", "retroarch", "121", "Pokemon Emerald Version.state.auto"), state.LocalPath);
        Assert.Equal("autosave", save.Slot);
        Assert.Equal("mgba", save.Emulator);
        Assert.Equal("mgba_libretro", save.Core);

        string cfg = File.ReadAllText(Path.Combine(install, "retroarch.cfg"));
        Assert.Contains($"savefile_directory = \"{Path.GetDirectoryName(save.LocalPath)}\"", cfg);
        Assert.Contains($"savestate_directory = \"{Path.GetDirectoryName(state.LocalPath)}\"", cfg);
        Assert.Contains("savestate_auto_save = \"true\"", cfg);     // save the state when the game is closed...
        Assert.Contains("savestate_auto_load = \"true\"", cfg);     // ...and resume from it next time
        Assert.Contains("sort_savefiles_enable = \"false\"", cfg);  // no per-core subfolders: the path above is exact
        Assert.Contains("sort_savestates_enable = \"false\"", cfg);
    }

    [Fact]
    public void Two_games_with_the_same_file_name_do_not_share_saves()
    {
        string install = Path.Combine(_root, "ra");
        Directory.CreateDirectory(install);
        IReadOnlyList<SaveItem> a = EmulatorCatalog.RetroArch.SaveItems!(Context(install, "C:\\x\\Tetris.gb", 1));
        IReadOnlyList<SaveItem> b = EmulatorCatalog.RetroArch.SaveItems!(Context(install, "C:\\x\\Tetris.nes", 2));
        Assert.NotEqual(a[0].LocalPath, b[0].LocalPath);
    }
}

public sealed class SyncStampTests
{
    [Fact]
    public void The_same_server_copy_is_recognised_whether_the_time_has_microseconds_or_not()
    {
        // What the real server did: "...:37.7137990+00:00" in the upload response, "...:37+00:00" in the listing.
        DateTimeOffset response = DateTimeOffset.Parse("2026-11-11T15:06:37.7137990+00:00");
        DateTimeOffset listing = DateTimeOffset.Parse("2026-11-11T15:06:37+00:00");
        Assert.True(SyncStamp.Same(SyncStamp.FromTime(response, 20670502), SyncStamp.FromTime(listing, 20670502)));
    }

    [Fact]
    public void Stamps_saved_by_an_earlier_version_still_match_the_new_ones()
    {
        string oldFormat = "2026-11-11T15:06:37.7137990+00:00|20670502";
        Assert.True(SyncStamp.Same(oldFormat, SyncStamp.FromTime(DateTimeOffset.Parse("2026-11-11T15:06:37+00:00"), 20670502)));
    }

    [Fact]
    public void A_different_size_or_a_later_time_is_a_different_copy()
    {
        DateTimeOffset t = DateTimeOffset.Parse("2026-11-11T15:06:37+00:00");
        Assert.False(SyncStamp.Same(SyncStamp.FromTime(t, 100), SyncStamp.FromTime(t, 101)));
        Assert.False(SyncStamp.Same(SyncStamp.FromTime(t, 100), SyncStamp.FromTime(t.AddMinutes(5), 100)));
    }

    [Fact]
    public void Content_hashes_are_compared_exactly()
    {
        Assert.True(SyncStamp.Same("abc123", "abc123"));
        Assert.False(SyncStamp.Same("abc123", "abc124"));
        Assert.False(SyncStamp.Same(null, "abc123"));
    }
}
