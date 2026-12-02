using RommFrontend.Core.Api;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Library;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for title updates kept with an Xbox 360 game on the server.</summary>
public sealed class XeniaUpdateTests : IDisposable
{
    private const uint Game = 0x4D5307D1;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-update-" + Guid.NewGuid().ToString("N"));

    public XeniaUpdateTests() => Directory.CreateDirectory(Path.Combine(_root, "dlc"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static byte[] Package(uint contentType) => StfsTestPackage.Build([new("patch.pxp", StfsTestPackage.Bytes(5000, 7))], contentType);

    [Fact]
    public void A_title_update_is_unpacked_under_its_own_type_with_a_header_and_is_installed_once()
    {
        string update = Path.Combine(_root, "dlc", "update");
        Directory.CreateDirectory(update);
        File.WriteAllBytes(Path.Combine(update, "tu00000001_00000000"), Package(XeniaDlc.TitleUpdateContent));
        string content = Path.Combine(_root, "content");

        DlcInstallResult first = XeniaDlc.Install(content, Path.Combine(_root, "dlc"), () => Game);

        Assert.Equal(1, first.Installed);
        Assert.Empty(first.Problems);
        (string folder, string header) = XeniaDlc.Target(content, Game, "tu00000001_00000000", XeniaDlc.TitleUpdateContent);
        Assert.Contains("000B0000", folder);
        Assert.True(File.Exists(Path.Combine(folder, "patch.pxp")));
        Assert.True(File.Exists(header));

        DlcInstallResult again = XeniaDlc.Install(content, Path.Combine(_root, "dlc"), () => Game);
        Assert.Equal(0, again.Installed);
        Assert.Equal(1, again.AlreadyThere);
    }

    [Fact]
    public void An_update_for_another_game_or_a_package_of_another_type_is_left_out_with_a_reason()
    {
        File.WriteAllBytes(Path.Combine(_root, "dlc", "other_game"), StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaDlc.TitleUpdateContent, titleId: 0x11111111));
        File.WriteAllBytes(Path.Combine(_root, "dlc", "a_theme"), Package(0x00030000));

        DlcInstallResult result = XeniaDlc.Install(Path.Combine(_root, "content"), Path.Combine(_root, "dlc"), () => Game);

        Assert.Equal(0, result.Installed);
        Assert.Equal(2, result.Problems.Count);
        Assert.Contains(result.Problems, p => p.Reason.Contains("another game"));
        Assert.Contains(result.Problems, p => p.Reason.Contains("downloadable content or a title update"));
    }

    [Fact]
    public async Task Update_files_are_fetched_beside_the_content_only_for_an_emulator_that_takes_them()
    {
        using (FakeRommServer server = new())
        {
            using (RommApiClient client = new(server.Url, "u", "p", false))
            {
                AppPaths paths = new(_root);
                paths.EnsureCreated();
                CacheService cache = new(paths, () => client);
                RommRom rom = new()
                {
                    Id = 172, PlatformId = 9, PlatformSlug = "xbox360", FsName = "Game",
                    Files =
                    [
                        new RommRomFile { Id = 30, FileName = "Game.zip", Category = "game", FileSizeBytes = 5 },
                        new RommRomFile { Id = 31, FileName = "Pack.zip", Category = "dlc", FilePath = "roms/xbox360/Game/dlc", FileSizeBytes = 5 },
                        new RommRomFile { Id = 32, FileName = "Pack.zip", Category = "update", FilePath = "roms/xbox360/Game/update", FileSizeBytes = 5 },
                    ],
                };

                string? dir = await cache.EnsureDlcAsync(rom, null, default);               // content only
                Assert.Equal("DLC31", File.ReadAllText(Path.Combine(dir!, "Pack.zip")));
                Assert.False(Directory.Exists(Path.Combine(dir!, "update")));

                await cache.EnsureDlcAsync(rom, null, default, includeUpdates: true);       // the same name in dlc and update does not clash
                Assert.Equal("DLC31", File.ReadAllText(Path.Combine(dir!, "Pack.zip")));
                Assert.Equal("DLC32", File.ReadAllText(Path.Combine(dir!, "update", "Pack.zip")));
                Assert.Equal(2, server.ContentRequests);

                Assert.True(EmulatorCatalog.ById("xenia")!.UpdatesWithDlc);
                Assert.False(EmulatorCatalog.ById("ppsspp")!.UpdatesWithDlc);
            }
        }
    }
}
