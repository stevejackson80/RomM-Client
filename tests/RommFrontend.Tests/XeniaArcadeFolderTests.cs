using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for an Xbox 360 arcade game that the server files wholly under its dlc folder.</summary>
public sealed class XeniaArcadeFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-arcade-" + Guid.NewGuid().ToString("N"));

    public XeniaArcadeFolderTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    [Fact]
    public void A_game_with_only_dlc_files_is_told_apart_from_one_with_a_game_file()
    {
        RommRomFile dlc = new() { Id = 1, FileName = "Game.zip", Category = "dlc" };
        Assert.True(RomFiles.HoldsOnlyDlc(new RommRom { Files = [dlc] }));
        Assert.False(RomFiles.HoldsOnlyDlc(new RommRom { Files = [dlc, new RommRomFile { Id = 2, FileName = "g.iso", Category = "game" }] }));
        Assert.False(RomFiles.HoldsOnlyDlc(new RommRom()));
    }

    [Fact]
    public async Task The_game_is_downloaded_from_the_dlc_files_and_the_package_in_its_zip_is_what_launches()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new() { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Arcade Pinball" };   // as the list endpoint gives it

                string path = await cache.EnsureRomAsync(rom, null, default);

                Assert.True(File.Exists(path));
                Assert.True(XeniaLicense.IsArcadeGame(path));                 // the package itself, out of its ZIP
                Assert.Equal(path, await cache.EnsureRomAsync(rom, null, default));   // cached: nothing more is fetched
                Assert.Equal(1, server.ContentRequests);

                string? dlc = await cache.EnsureDlcAsync(new RommRom { Id = 173, PlatformId = 9, PlatformSlug = "xbox360", Files = [new RommRomFile { Id = 41, FileName = "Game.zip", Category = "dlc", FileSizeBytes = FakeRommServer.ArcadeGameZip.Length }] }, null, default);
                Assert.NotNull(dlc);
                Assert.Equal(1, server.ContentRequests);                      // the zip was already there
            }
        }
    }

    [Fact]
    public void The_dlc_installer_leaves_the_game_package_alone_without_reporting_it()
    {
        string dlc = Path.Combine(_root, "dlc");
        Directory.CreateDirectory(dlc);
        File.WriteAllBytes(Path.Combine(dlc, "Game"), StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent));

        DlcInstallResult result = XeniaDlc.Install(Path.Combine(_root, "content"), dlc, () => null);

        Assert.Equal(0, result.Installed);
        Assert.Empty(result.Problems);
        Assert.False(Directory.Exists(Path.Combine(_root, "content")));
    }

    [Fact]
    public void A_folder_with_no_arcade_package_gives_none()
    {
        string dlc = Path.Combine(_root, "dlc");
        Directory.CreateDirectory(dlc);
        File.WriteAllBytes(Path.Combine(dlc, "Pack"), StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], 2));
        Assert.Null(XeniaArcadePackage.Find(dlc, Path.Combine(_root, "game")));
        Assert.Null(XeniaArcadePackage.Find(Path.Combine(_root, "missing"), Path.Combine(_root, "game")));
    }

    [Fact]
    public void A_file_beside_an_ArcadeInfo_file_is_not_taken_for_the_game_only_the_package_is()
    {
        string dlc = Path.Combine(_root, "dlc");
        Directory.CreateDirectory(dlc);
        File.WriteAllText(Path.Combine(dlc, "ArcadeInfo.xml"), "<ArcadeInfo />");
        File.WriteAllText(Path.Combine(dlc, "a_readme.txt"), "read me");                       // sorts before the package
        File.WriteAllBytes(Path.Combine(dlc, "z_package"), StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent));

        Assert.Equal(Path.Combine(dlc, "z_package"), XeniaArcadePackage.Find(dlc, Path.Combine(_root, "game")));
    }
}
