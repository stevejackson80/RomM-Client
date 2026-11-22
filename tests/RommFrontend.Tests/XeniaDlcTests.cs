using System.IO.Compression;
using System.Text;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for Xenia DLC.</summary>
public sealed class XeniaDlcTests : IDisposable
{
    private const uint Game = 0x4D5307D1;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-dlc-" + Guid.NewGuid().ToString("N"));
    private string Dlc => Path.Combine(_root, "dlc");
    private string Content => Path.Combine(_root, "content");

    public XeniaDlcTests() => Directory.CreateDirectory(Dlc);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static StfsPackage Open(byte[] bytes) => StfsPackage.Open(new MemoryStream(bytes), out _)!;

    private static StfsTestPackage.File[] SomeFiles() =>
    [
        new("a.bin", StfsTestPackage.Bytes(10000, 1)),
        new("b.bin", StfsTestPackage.Bytes(4096, 2), "Folder"),
    ];

    private void AddZip(string name, string packageName, byte[] package)
    {
        using (ZipArchive zip = ZipFile.Open(Path.Combine(Dlc, name), ZipArchiveMode.Create))
        {
            using (Stream s = zip.CreateEntry(packageName).Open())
            {
                s.Write(package);
            }
        }
    }

    private DlcInstallResult Install(uint? game = Game) => XeniaDlc.Install(Content, Dlc, () => game);

    [Fact]
    public void A_whole_package_checks_out_and_unpacks_with_its_folders()
    {
        byte[] bytes = StfsTestPackage.Build(SomeFiles());
        StfsPackage package = Open(bytes);
        Assert.Empty(package.Verify());
        Assert.Equal("Pack 1", package.Info.DisplayName);
        Assert.Equal("Test Game", package.Info.TitleName);

        string folder = Path.Combine(_root, "out");
        package.ExtractTo(folder);
        Assert.Equal(StfsTestPackage.Bytes(10000, 1), File.ReadAllBytes(Path.Combine(folder, "a.bin")));
        Assert.Equal(StfsTestPackage.Bytes(4096, 2), File.ReadAllBytes(Path.Combine(folder, "Folder", "b.bin")));
    }

    [Fact]
    public void A_package_with_more_than_one_group_of_blocks_checks_out_and_unpacks()
    {
        byte[] big = StfsTestPackage.Bytes(400 * 4096 - 17, 9);
        byte[] bytes = StfsTestPackage.Build([new("big.bin", big), new("small.bin", StfsTestPackage.Bytes(5, 3))], extraBlocks: 5);
        StfsPackage package = Open(bytes);
        Assert.Empty(package.Verify());
        Assert.Equal(bytes.Length, package.ExpectedLength);

        string folder = Path.Combine(_root, "out");
        package.ExtractTo(folder);
        Assert.Equal(big, File.ReadAllBytes(Path.Combine(folder, "big.bin")));
    }

    [Fact]
    public void Files_whose_blocks_are_not_in_a_row_are_followed_along_their_chain()
    {
        byte[] one = StfsTestPackage.Bytes(3 * 4096, 4);
        byte[] two = StfsTestPackage.Bytes(2 * 4096 + 100, 5);
        StfsPackage package = Open(StfsTestPackage.Build([new("one.bin", one, Chained: true), new("two.bin", two, Chained: true)]));
        Assert.Empty(package.Verify());

        string folder = Path.Combine(_root, "out");
        package.ExtractTo(folder);
        Assert.Equal(one, File.ReadAllBytes(Path.Combine(folder, "one.bin")));
        Assert.Equal(two, File.ReadAllBytes(Path.Combine(folder, "two.bin")));
    }

    [Theory]
    [InlineData("a data block", 0xB000 + 3 * 4096 + 10)]
    [InlineData("a hash table", 0xB000 + 4096 + 0x30)]
    public void A_damaged_block_or_hash_table_is_found(string what, int at)
    {
        byte[] bytes = StfsTestPackage.Build(SomeFiles());
        bytes[at] ^= 0xFF;
        Assert.True(Open(bytes).Verify().Count > 0, what);
    }

    [Fact]
    public void A_changed_header_is_found_and_so_is_a_package_that_is_cut_short_or_has_more_on_the_end()
    {
        byte[] changed = StfsTestPackage.Build(SomeFiles());
        changed[0x411 + 3] ^= 1;
        Assert.Contains(Open(changed).Verify(), p => p.Contains("header"));

        byte[] whole = StfsTestPackage.Build(SomeFiles());
        Assert.Contains(Open(whole[..^4096]).Verify(), p => p.Contains("cut short"));
        Assert.Contains(Open([.. whole, .. new byte[100]]).Verify(), p => p.Contains("longer"));
    }

    [Fact]
    public void Installing_unpacks_the_package_and_writes_the_header_file_Xenia_looks_for()
    {
        AddZip("Pack 1.zip", "ABCDEF0123456789", StfsTestPackage.Build(SomeFiles()));

        DlcInstallResult result = Install();

        Assert.Equal(1, result.Installed);
        Assert.Empty(result.Problems);
        (string? folder, string? header) = XeniaDlc.Target(Content, Game, "ABCDEF0123456789");
        Assert.EndsWith(Path.Combine("0000000000000000", "4D5307D1", "00000002", "ABCDEF0123456789"), folder);
        Assert.True(File.Exists(Path.Combine(folder, "a.bin")));
        Assert.Equal(XeniaDlc.HeaderFile(Open(StfsTestPackage.Build(SomeFiles())).Info, "ABCDEF0123456789"), File.ReadAllBytes(header));
        Assert.Empty(Directory.GetFiles(Dlc, ".extracting-*"));
    }

    [Fact]
    public void Installing_again_leaves_what_is_there_alone()
    {
        AddZip("Pack 1.zip", "ABCDEF0123456789", StfsTestPackage.Build(SomeFiles()));
        Install();
        DlcInstallResult again = Install();
        Assert.Equal(0, again.Installed);
        Assert.Equal(1, again.AlreadyThere);
    }

    [Fact]
    public void A_package_that_is_not_in_a_ZIP_is_installed_too()
    {
        File.WriteAllBytes(Path.Combine(Dlc, "1234567890ABCDEF"), StfsTestPackage.Build(SomeFiles()));
        Assert.Equal(1, Install().Installed);
    }

    [Fact]
    public void Files_that_are_not_packages_are_ignored()
    {
        File.WriteAllText(Path.Combine(Dlc, "readme.txt"), "hello");
        DlcInstallResult result = Install();
        Assert.Equal(0, result.Installed);
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void A_damaged_package_is_not_installed_and_the_player_is_told_once()
    {
        byte[] bytes = StfsTestPackage.Build(SomeFiles());
        bytes[0xB000 + 3 * 4096 + 10] ^= 0xFF;
        AddZip("Pack 1.zip", "ABCDEF0123456789", bytes);

        DlcInstallResult first = Install();
        Assert.Equal(0, first.Installed);
        DlcProblem problem = Assert.Single(first.Problems);
        Assert.Contains("Pack 1.zip", problem.File);
        Assert.Contains("Pack 1.zip", first.ProblemText());
        Assert.False(Directory.Exists(Path.Combine(Content, "0000000000000000")));

        Assert.Empty(Install().Problems);
    }

    [Fact]
    public void A_package_for_another_game_is_left_out_and_named()
    {
        AddZip("Other.zip", "ABCDEF0123456789", StfsTestPackage.Build(SomeFiles(), titleId: 0x4D530910, titleName: "Other Game"));
        DlcInstallResult result = Install();
        Assert.Equal(0, result.Installed);
        string text = Assert.Single(result.Problems).Reason;
        Assert.Contains("Other Game", text);
        Assert.Contains("4D530910", text);
    }

    [Fact]
    public void When_the_game_s_title_is_not_known_the_package_is_still_installed()
    {
        AddZip("Pack 1.zip", "ABCDEF0123456789", StfsTestPackage.Build(SomeFiles(), titleId: 0x4D530910));
        Assert.Equal(1, Install(game: null).Installed);
    }

    [Fact]
    public void A_package_that_is_not_downloadable_content_is_left_out()
    {
        AddZip("Save.zip", "ABCDEF0123456789", StfsTestPackage.Build(SomeFiles(), contentType: 1));
        Assert.Contains("not downloadable content", Assert.Single(Install().Problems).Reason);
    }

    [Fact]
    public void A_ZIP_with_no_package_in_it_is_reported()
    {
        using (ZipArchive zip = ZipFile.Open(Path.Combine(Dlc, "Empty.zip"), ZipArchiveMode.Create))
        {
            using (Stream s = zip.CreateEntry("notes.txt").Open())
            {
                s.Write("hello"u8);
            }
        }
        Assert.Contains("no Xbox 360 content package", Assert.Single(Install().Problems).Reason);
    }

    [Fact]
    public void A_file_that_is_not_a_ZIP_but_is_named_like_one_is_reported()
    {
        File.WriteAllBytes(Path.Combine(Dlc, "Broken.zip"), new byte[200]);
        Assert.Single(Install().Problems);
    }

    [Fact]
    public void The_title_ID_is_read_from_a_game_executable_in_a_disc_image_a_folder_and_on_its_own()
    {
        byte[] xex = Xex(0x545107D7);
        string xexPath = Path.Combine(_root, "game.xex");
        File.WriteAllBytes(xexPath, xex);
        Assert.Equal(0x545107D7u, XboxDiscImage.TryReadTitleId(xexPath));

        string folder = Path.Combine(_root, "extracted");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "default.xex"), xex);
        Assert.Equal(0x545107D7u, XboxDiscImage.TryReadTitleId(folder));

        foreach (long offset in new long[] { 0, 0x2080000 })
        {
            string iso = Path.Combine(_root, $"game-{offset}.iso");
            File.WriteAllBytes(iso, Image(xex, offset));
            Assert.Equal(0x545107D7u, XboxDiscImage.TryReadTitleId(iso));
        }
    }

    [Fact]
    public void The_title_ID_is_not_known_for_something_that_is_not_a_game()
    {
        string path = Path.Combine(_root, "junk.iso");
        File.WriteAllBytes(path, new byte[100000]);
        Assert.Null(XboxDiscImage.TryReadTitleId(path));
        Assert.Null(XboxDiscImage.TryReadTitleId(Path.Combine(_root, "missing.iso")));
    }

    private static byte[] Xex(uint titleId)
    {
        byte[] b = new byte[0x200];
        Encoding.ASCII.GetBytes("XEX2").CopyTo(b, 0);
        Be(b, 0x14, 1);
        Be(b, 0x18, 0x00040006);
        Be(b, 0x1C, 0x100);          // where the execution info is
        Be(b, 0x100 + 12, titleId);
        return b;
    }

    /// <summary>A disc image with the game's file system at <paramref name="partition"/> and default.xex in its top folder.</summary>
    private static byte[] Image(byte[] xex, long partition)
    {
        byte[] image = new byte[partition + 40 * 2048 + xex.Length];
        int volume = (int)partition + 32 * 2048;
        Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA").CopyTo(image, volume);
        Le(image, volume + 0x14, 33);          // the root folder's sector
        Le(image, volume + 0x18, 2048);
        int entry = (int)partition + 33 * 2048;
        Le(image, entry + 4, 34);              // default.xex starts here
        Le(image, entry + 8, (uint)xex.Length);
        image[entry + 12] = 0x20;
        image[entry + 13] = 11;
        Encoding.ASCII.GetBytes("default.xex").CopyTo(image, entry + 14);
        xex.CopyTo(image, (int)partition + 34 * 2048);
        return image;
    }

    private static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Le(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
}
