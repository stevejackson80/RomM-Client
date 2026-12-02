using System.Buffers.Binary;
using System.IO.Compression;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests that, of several title updates kept with a game, the newest is the one Xenia gets.</summary>
public sealed class XeniaNewestUpdateTests : IDisposable
{
    private const uint Game = 0x4D5307D1;
    private const string Shared = "tu00000001_00000000";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-newest-" + Guid.NewGuid().ToString("N"));

    public XeniaNewestUpdateTests() => Directory.CreateDirectory(Dlc);

    private string Dlc => Path.Combine(_root, "dlc");

    private string Content => Path.Combine(_root, "content");

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    /// <summary>An update package whose default.xexp says it brings the game to <paramref name="version"/>.</summary>
    private static byte[] Update(uint version) => Package(new StfsTestPackage.File("default.xexp", Patch(version)));

    private static byte[] Package(params StfsTestPackage.File[] files) => StfsTestPackage.Build(files, XeniaDlc.TitleUpdateContent);

    private static byte[] Patch(uint version)
    {
        byte[] xexp = new byte[0x200];
        BinaryPrimitives.WriteUInt32BigEndian(xexp, 0x58455832);
        BinaryPrimitives.WriteUInt32BigEndian(xexp.AsSpan(0x14), 1);
        BinaryPrimitives.WriteUInt32BigEndian(xexp.AsSpan(0x18), 0x5FF);
        BinaryPrimitives.WriteUInt32BigEndian(xexp.AsSpan(0x1C), 0x100);
        BinaryPrimitives.WriteUInt32BigEndian(xexp.AsSpan(0x104), version);
        return xexp;
    }

    private void Server(string zipName, string packageName, uint version)
    {
        using (ZipArchive zip = ZipFile.Open(Path.Combine(Dlc, zipName), ZipArchiveMode.Create))
        {
            using (Stream entry = zip.CreateEntry(packageName).Open())
            {
                entry.Write(Update(version));
            }
        }
    }

    private string Installed(string packageName) => XeniaDlc.Target(Content, Game, packageName, XeniaDlc.TitleUpdateContent).Folder;

    private uint? Version(string packageName) => XexPatchVersion.ReadFolder(Installed(packageName));

    private DlcInstallResult Install() => XeniaDlc.Install(Content, Dlc, () => Game);

    [Fact]
    public void Of_updates_that_share_a_package_name_only_the_newest_is_installed_and_only_once()
    {
        Server("TU1.zip", "TU_first", 0x101);
        Server("TU2.zip", Shared, 0x201);
        Server("TU3.zip", Shared, 0x401);
        Server("TU4.zip", Shared, 0x301);   // the file names don't say which is newest

        DlcInstallResult first = Install();

        Assert.Equal(1, first.Installed);
        Assert.Empty(first.Problems);
        Assert.Equal(0x401u, Version(Shared));
        Assert.False(Directory.Exists(Installed("TU_first")));

        DlcInstallResult again = Install();
        Assert.Equal(0, again.Installed);
        Assert.Equal(1, again.AlreadyThere);
    }

    [Fact]
    public void Older_updates_installed_before_are_replaced_by_the_newest()
    {
        Server("TU1.zip", "TU_first", 0x101);
        Install();
        File.Move(Path.Combine(Dlc, "TU1.zip"), Path.Combine(_root, "aside"));
        Server("TU2.zip", Shared, 0x201);
        Install();
        File.Move(Path.Combine(_root, "aside"), Path.Combine(Dlc, "TU1.zip"));
        Assert.Equal(0x201u, Version(Shared));
        Server("TU4.zip", Shared, 0x401);

        DlcInstallResult result = Install();

        Assert.Equal(1, result.Installed);
        Assert.Equal(0x401u, Version(Shared));
        Assert.False(Directory.Exists(Installed("TU_first")));
        Assert.False(File.Exists(XeniaDlc.Target(Content, Game, "TU_first", XeniaDlc.TitleUpdateContent).Header));
    }

    [Fact]
    public void An_older_update_the_server_no_longer_has_is_removed_when_a_newer_one_goes_in()
    {
        Server("TU1.zip", "TU_first", 0x101);
        Install();
        File.Delete(Path.Combine(Dlc, "TU1.zip"));
        Server("TU4.zip", Shared, 0x401);

        Install();

        Assert.False(Directory.Exists(Installed("TU_first")));
        Assert.Equal(0x401u, Version(Shared));
    }

    [Fact]
    public void Updates_that_do_not_say_their_version_are_all_installed_and_none_is_removed()
    {
        foreach (string name in new[] { "tu_a", "tu_b" })
            File.WriteAllBytes(Path.Combine(Dlc, name), StfsTestPackage.Build([new("patch.pxp", StfsTestPackage.Bytes(100, 3))], XeniaDlc.TitleUpdateContent));

        DlcInstallResult result = Install();

        Assert.Equal(2, result.Installed);
        Assert.True(Directory.Exists(Installed("tu_a")));
        Assert.True(Directory.Exists(Installed("tu_b")));
        // That they don't say is noted, so the next start doesn't unpack them to ask again.
        Assert.Equal(2, File.ReadAllLines(Path.Combine(Dlc, ".xenia-update-versions")).Count(l => l.StartsWith("-|", StringComparison.Ordinal)));
        Assert.Equal(2, Install().AlreadyThere);
    }

    [Fact]
    public void A_ZIP_that_is_damaged_partway_through_is_reported_and_the_other_updates_still_install()
    {
        Server("TU2.zip", Shared, 0x201);
        string damaged = Path.Combine(Dlc, "TU4.zip");
        using (ZipArchive zip = ZipFile.Open(damaged, ZipArchiveMode.Create))
        {
            using (Stream entry = zip.CreateEntry(Shared, CompressionLevel.Optimal).Open())
            {
                entry.Write(StfsTestPackage.Build([new("big.bin", System.Security.Cryptography.RandomNumberGenerator.GetBytes(200_000))], XeniaDlc.TitleUpdateContent));
            }
        }
        byte[] bytes = File.ReadAllBytes(damaged);
        bytes.AsSpan(bytes.Length / 2, 4000).Fill(0xFF);   // well past the header, inside the compressed data
        File.WriteAllBytes(damaged, bytes);

        DlcInstallResult result = Install();

        Assert.Equal(1, result.Installed);
        Assert.Equal("TU4.zip", Assert.Single(result.Problems).File);
        Assert.Equal(0x201u, Version(Shared));
    }

    [Fact]
    public void Updates_replaced_under_the_same_name_are_all_kept()
    {
        foreach (uint version in new uint[] { 0x201, 0x301, 0x401 })
        {
            File.Delete(Path.Combine(Dlc, "TU.zip"));
            Server("TU.zip", Shared, version);
            File.SetLastWriteTimeUtc(Path.Combine(Dlc, "TU.zip"), new DateTime(2020, 1, 1).AddDays(version));
            Install();
        }

        string kept = Path.Combine(Content, XeniaDlc.ReplacedFolder, Game.ToString("X8"), Shared);
        Assert.Equal(0x401u, Version(Shared));
        Assert.Equal(0x201u, XexPatchVersion.ReadFolder(kept));
        Assert.Equal(0x301u, XexPatchVersion.ReadFolder(kept + "_2"));
    }

    [Fact]
    public void An_update_that_does_not_say_its_version_beside_one_that_does_is_left_out_and_said_once()
    {
        Server("TU2.zip", Shared, 0x201);
        File.WriteAllBytes(Path.Combine(Dlc, "tu_unknown"), StfsTestPackage.Build([new("patch.pxp", StfsTestPackage.Bytes(100, 3))], XeniaDlc.TitleUpdateContent));

        DlcInstallResult first = Install();

        Assert.Equal("tu_unknown", Assert.Single(first.Problems).File);
        Assert.False(Directory.Exists(Installed("tu_unknown")));
        Assert.Empty(Install().Problems);
        File.Delete(Path.Combine(Dlc, "TU2.zip"));
        Assert.Equal(0, Install().Installed);                 // never beside one that does say: Xenia could apply either
        Assert.False(Directory.Exists(Installed("tu_unknown")));
        Directory.Delete(Installed(Shared), true);
        Assert.Equal(1, Install().Installed);                 // still a candidate once Xenia has none that says
        Assert.True(Directory.Exists(Installed("tu_unknown")));
    }

    [Fact]
    public void An_older_update_that_is_in_use_is_kept_and_the_player_is_told()
    {
        if (!OperatingSystem.IsWindows()) return;   // only Windows refuses to move a folder with an open file
        Server("TU2.zip", Shared, 0x201);
        Install();
        Server("TU4.zip", Shared, 0x401);

        using (FileStream held = File.OpenRead(Path.Combine(Installed(Shared), "default.xexp")))
        {
            DlcInstallResult blocked = Install();
            Assert.True(Assert.Single(blocked.Problems).Local);
            Assert.Contains("Close Xenia", blocked.ProblemText());
            Assert.DoesNotContain("RomM server", blocked.ProblemText());
        }

        Assert.Equal(1, Install().Installed);
        Assert.Equal(0x401u, Version(Shared));
    }

    [Theory]
    [InlineData("default.xexp", 0x201u)]   // the game's own patch decides, whatever its libraries' patches say
    [InlineData("other.xexp", 0x901u)]     // without one, the highest
    public void The_version_is_read_the_same_from_a_package_and_once_installed(string first, uint expected)
    {
        byte[] bytes = Package(new(first, Patch(0x201)), new("library.xexp", Patch(0x901)), new("small.xexp", Patch(0x101)));
        using (MemoryStream stream = new(bytes))
        {
            Assert.Equal(expected, XexPatchVersion.Read(StfsPackage.Open(stream, out string? _)!));
        }
        File.WriteAllBytes(Path.Combine(Dlc, Shared), bytes);

        Install();

        Assert.Equal(expected, Version(Shared));
    }

    [Fact]
    public void Of_two_entries_with_one_name_the_one_that_was_checked_is_the_one_installed()
    {
        using (ZipArchive zip = ZipFile.Open(Path.Combine(Dlc, "two.zip"), ZipArchiveMode.Create))
        {
            foreach (byte[] bytes in new[]
            {
                StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], XeniaLicense.ArcadeContent, titleId: 0x11111111),
                StfsTestPackage.Build([new("b.bin", StfsTestPackage.Bytes(100, 2))]),
            })
            {
                using (Stream entry = zip.CreateEntry("pack").Open())
                {
                    entry.Write(bytes);
                }
            }
        }

        DlcInstallResult result = Install();

        Assert.Equal(1, result.Installed);
        Assert.True(File.Exists(Path.Combine(XeniaDlc.Target(Content, Game, "pack").Folder, "b.bin")));
        Assert.False(Directory.Exists(Path.Combine(Content, "0000000000000000", "11111111")));
    }

    [Theory]
    [InlineData("...")]
    [InlineData("pack.")]
    [InlineData("pack ")]
    public void A_package_name_ending_in_a_dot_or_a_space_is_refused(string name)
    {
        Server("TU1.zip", Shared, 0x101);
        Install();
        Server("bad.zip", name, 0x901);

        DlcInstallResult result = Install();

        Assert.Contains("can't be used", Assert.Single(result.Problems).Reason);
        Assert.Equal(0x101u, Version(Shared));
    }

    [Fact]
    public void A_newer_update_that_is_already_there_is_left_alone()
    {
        Server("TU4.zip", Shared, 0x401);
        Install();
        File.Delete(Path.Combine(Dlc, "TU4.zip"));
        Server("TU2.zip", Shared, 0x201);

        DlcInstallResult result = Install();

        Assert.Equal(0, result.Installed);
        Assert.Equal(0x401u, Version(Shared));
    }

    [Fact]
    public void A_damaged_newest_update_is_reported_and_the_next_newest_is_installed()
    {
        Server("TU2.zip", Shared, 0x201);
        byte[] damaged = Update(0x401);
        damaged[^1] ^= 0xFF;
        File.WriteAllBytes(Path.Combine(Dlc, "TU_damaged"), damaged);

        DlcInstallResult result = Install();

        Assert.Equal(1, result.Installed);
        Assert.Single(result.Problems);
        Assert.Equal(0x201u, Version(Shared));
    }
}
