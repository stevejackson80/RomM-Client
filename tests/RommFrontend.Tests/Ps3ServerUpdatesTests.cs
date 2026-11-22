using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;

namespace RommFrontend.Tests;

/// <summary>Tests for PS3 server updates.</summary>
public sealed class Ps3ServerUpdatesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "romm-ps3srv-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRommServer _server = new();

    public Ps3ServerUpdatesTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { _server.Dispose(); try { Directory.Delete(_dir, true); } catch { } }

    // ---- reading an update's version from its name

    [Theory]
    [InlineData("UP0006-BLUS30464_00-SKATE030UPDATE05-A0105-V0100-PE.pkg", "01.05")]
    [InlineData("EP9000-BCES00664_00-WHDPATCH25100000-A0251-V0100-PE.pkg", "02.51")]
    [InlineData("a-A1000-V0100.pkg", "10.00")]
    [InlineData("my update.pkg", null)]
    [InlineData("game-V0100-A.pkg", null)]
    public void An_update_files_version_comes_from_its_name(string name, string? version) =>
        Assert.Equal(version, Ps3Updates.VersionFromFileName(name));

    // ---- Sony's list together with the server's

    private static RommRomFile OnServer(string name, int id) => new() { Id = id, FileName = name, Category = "update", FileSizeBytes = 99 };

    [Fact]
    public void A_version_the_server_holds_uses_its_copy_and_one_only_the_server_has_is_listed()
    {
        Ps3Patch[] sony = new[]
        {
            new Ps3Patch("02.10", 1000, "aa", "https://sony/EP-A0210-V0100-PE.pkg"),
            new Ps3Patch("02.50", 2000, "bb", "https://sony/EP-A0250-V0100-PE.pkg"),
        };
        RommRomFile[] server = new[]
        {
            OnServer("EP-A0250-V0100-PE.pkg", 7),          // also from Sony
            OnServer("Patch-A0251-V0100-PE.pkg", 8),       // only on the server
            OnServer("readme.pkg", 9),                     // no version in the name: ignored
        };

        List<Ps3Patch> merged = Ps3Updates.Merge(sony, server);

        Assert.Equal(["02.10", "02.50", "02.51"], merged.Select(p => p.Version));
        Assert.Null(merged[0].ServerFile);
        Assert.Equal(7, merged[1].ServerFile!.Id);
        Assert.Equal("bb", merged[1].Sha1);                // Sony's checksum is kept to check the server's copy by
        Assert.Equal(8, merged[2].ServerFile!.Id);
        Assert.Equal("", merged[2].Sha1);
        Assert.Equal("Patch-A0251-V0100-PE.pkg", merged[2].FileName);
        Assert.Equal("EP-A0210-V0100-PE.pkg", merged[0].FileName);
    }

    [Fact]
    public void With_no_server_files_the_list_is_Sonys_alone() =>
        Assert.Single(Ps3Updates.Merge([new Ps3Patch("01.05", 1, "a", "https://sony/x-A0105-V0100.pkg")], []));

    [Fact]
    public void Update_files_are_those_in_the_update_category()
    {
        RommRom rom = new() { Files = [OnServer("a.pkg", 1), new RommRomFile { Id = 2, FileName = "b.pkg", Category = "dlc" }, new RommRomFile { Id = 3, FileName = "g.iso", Category = "game" }] };
        Assert.Equal(["a.pkg"], RomFiles.UpdateFiles(rom).Select(f => f.FileName));
    }

    // ---- uploading to the server

    private string MakeFile(int bytes)
    {
        byte[] data = new byte[bytes];
        new Random(3).NextBytes(data);
        string path = Path.Combine(_dir, "up.pkg");
        File.WriteAllBytes(path, data);
        return path;
    }

    [Fact]
    public async Task A_file_is_uploaded_in_equal_chunks_into_the_games_update_folder()
    {
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            string file = MakeFile(10 * 1024 * 1024 + 123);   // three 4 MB chunks' worth: sent as equal chunks and a shorter last one

            await client.UploadRomFileAsync(platformId: 4, romId: 239, "update", file, "UP-A0105-V0100-PE.pkg", null);

            (int RomId, int PlatformId, string Folder, string Name, byte[] Bytes) uploaded = Assert.Single(_server.Uploaded);
            Assert.Equal((239, 4, "update", "UP-A0105-V0100-PE.pkg"), (uploaded.RomId, uploaded.PlatformId, uploaded.Folder, uploaded.Name));
            Assert.Equal(File.ReadAllBytes(file), uploaded.Bytes);
            Assert.Equal(3, _server.UploadChunks);
        }
    }

    [Fact]
    public async Task Uploading_a_file_that_is_already_there_is_not_an_error()
    {
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            string file = MakeFile(1000);
            await client.UploadRomFileAsync(4, 239, "update", file, "a.pkg", null);
            await client.UploadRomFileAsync(4, 239, "update", file, "a.pkg", null);
            Assert.Single(_server.Uploaded);
        }
    }

    [Fact]
    public async Task An_account_that_may_not_add_files_is_told_so()
    {
        _server.DenyWriteScope = true;
        using (RommApiClient client = new(_server.Url, "u", "p", false))
        {
            RommApiException ex = await Assert.ThrowsAsync<RommApiException>(() => client.UploadRomFileAsync(4, 239, "update", MakeFile(10), "a.pkg", null));
            Assert.Contains("isn't allowed to add files", ex.Message);
            Assert.Empty(_server.Uploaded);

            await client.GetPlatformsAsync();   // the ordinary sign-in is unaffected
        }
    }

    [Fact]
    public async Task An_API_key_without_that_permission_is_told_so()
    {
        using (RommApiClient client = new(_server.Url, null, FakeRommServer.Token, true))
        {
            RommApiException ex = await Assert.ThrowsAsync<RommApiException>(() => client.UploadRomFileAsync(4, 239, "update", MakeFile(10), "a.pkg", null));
            Assert.Contains("isn't allowed to add files", ex.Message);
        }
    }
}
