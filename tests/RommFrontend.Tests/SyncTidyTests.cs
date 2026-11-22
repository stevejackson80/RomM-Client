using RommFrontend.Core.Api;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for sync tidy.</summary>
public sealed class SyncTidyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-tidy-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();

    public void Dispose() { _server.Dispose(); try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public async Task Sync_shows_chakan_once_and_hides_its_save_state()
    {
        AppPaths paths = new(_root); paths.EnsureCreated();
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {

            LibrarySnapshot snap = await new RommFrontend.Core.Storage.LibraryService(paths).SyncAsync(client, null, default);

            List<RommRom> chakan = snap.Roms.Where(r => r.Title == "Chakan").ToList();
            Assert.Single(chakan);
            Assert.EndsWith(".SMD", chakan[0].FsName);
            Assert.DoesNotContain(snap.AllRoms, r => r.FsName.EndsWith(".gs0"));

            // The tidy-up is what gets saved, so it also holds offline and after a restart.
            LibrarySnapshot reloaded = new RommFrontend.Core.Storage.LibraryService(paths).LoadCached()!;
            Assert.Single(reloaded.Roms, r => r.Title == "Chakan");
        }
    }
}
