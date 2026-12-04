using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests installing a pack the way newer Xenia builds read it: the package file itself, with no header file.</summary>
public sealed class XeniaWholePackageTests : IDisposable
{
    private const uint Game = 0x4D5307D1;
    private const string Package = "ABCDEF0123456789";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xenia-whole-" + Guid.NewGuid().ToString("N"));
    private string Dlc => Path.Combine(_root, "dlc");
    private string Content => Path.Combine(_root, "content");
    private string Installed => XeniaDlc.Target(Content, Game, Package).Folder;
    private string Header => XeniaDlc.Target(Content, Game, Package).Header;

    public XeniaWholePackageTests()
    {
        Directory.CreateDirectory(Dlc);
        File.WriteAllBytes(Path.Combine(Dlc, Package), StfsTestPackage.Build([new("a.bin", StfsTestPackage.Bytes(100, 1))], licences: [1u]));
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private DlcInstallResult Install(bool whole) => XeniaDlc.Install(Content, Dlc, () => Game, wholePackages: whole);

    private void AssertWhole()
    {
        Assert.Equal(File.ReadAllBytes(Path.Combine(Dlc, Package)), File.ReadAllBytes(Installed));
        Assert.False(File.Exists(Header));
    }

    [Fact]
    public void A_pack_is_put_in_place_as_its_package_file_once()
    {
        Assert.Equal(1, Install(whole: true).Installed);
        AssertWhole();

        DlcInstallResult again = Install(whole: true);
        Assert.Equal((0, 1), (again.Installed, again.AlreadyThere));
        Assert.Empty(Directory.GetFileSystemEntries(Content, ".installing-*"));
    }

    [Fact]
    public void A_pack_unpacked_for_an_older_Xenia_is_replaced_by_its_package_file()
    {
        Install(whole: false);
        Assert.True(Directory.Exists(Installed));

        Assert.Equal(1, Install(whole: true).Installed);

        AssertWhole();
    }

    [Fact]
    public void Going_back_to_an_older_Xenia_unpacks_the_pack_again()
    {
        Install(whole: true);

        DlcInstallResult back = Install(whole: false);

        Assert.Empty(back.Problems);
        Assert.True(File.Exists(Path.Combine(Installed, "a.bin")));
        Assert.True(File.Exists(Header));
    }

    [Theory]
    [InlineData("canary_experimental@02d2cb5cc on Mar 24 2026", false)]
    [InlineData("canary_experimental@60622f44f on Dec  2 2026", true)]
    [InlineData("canary_experimental@0123456 on Jan  5 2027", true)]
    [InlineData("canary_experimental@9369464 on Feb 13 2026", false)]
    [InlineData("canary_experimental@9090088 on Aug 23 2026", false)]
    [InlineData("canary_experimental@b11458e on Aug 24 2026", true)]
    [InlineData("a program that names no build", true)]
    public void The_build_date_inside_Xenia_says_which_way_it_reads_packs(string text, bool whole)
    {
        string exe = Path.Combine(_root, "xenia_canary.exe");
        File.WriteAllBytes(exe, [.. new byte[500], .. Encoding.ASCII.GetBytes(text + ")\0"), .. new byte[500]]);

        Assert.Equal(whole, XeniaBuild.ReadsPackageFiles(exe));
    }

    [Theory]
    [InlineData("--internal_display_resolution=0", "--custom_internal_display_resolution_x=640 --custom_internal_display_resolution_y=480")]
    [InlineData("--internal_display_resolution=8", "--custom_internal_display_resolution_x=1280 --custom_internal_display_resolution_y=720")]
    [InlineData("--internal_display_resolution=16", "--custom_internal_display_resolution_x=1920 --custom_internal_display_resolution_y=1080")]
    [InlineData("--user_language=1", "")]
    [InlineData("--vsync=false --user_language=12 --hid=sdl", "--vsync=false --hid=sdl")]
    public void A_current_Xenia_is_not_given_switches_it_refuses_to_start_with(string chosen, string given) =>
        Assert.Equal(given, XeniaBuild.FitArguments(chosen, currentBuild: true));

    [Fact]
    public void An_older_Xenia_gets_the_switches_as_chosen() =>
        Assert.Equal("--internal_display_resolution=16 --user_language=3",
            XeniaBuild.FitArguments("--internal_display_resolution=16 --user_language=3", currentBuild: false));

    [Fact]
    public void No_xenia_option_choice_passes_a_current_build_a_dropped_switch()
    {
        foreach (EmulatorOption option in EmulatorOptionCatalog.Xenia)
            foreach (OptionChoice choice in option.Choices)
            {
                string fitted = XeniaBuild.FitArguments(choice.Arguments, currentBuild: true);
                Assert.DoesNotContain("--user_language", fitted);
                Assert.DoesNotContain("--internal_display_resolution", fitted);
            }
    }

    [Theory]
    [InlineData("canary_experimental@0000001 on May 18 2026", false)]
    [InlineData("canary_experimental@99ea6da on May 19 2026", true)]
    [InlineData("a program that names no build", true)]
    public void The_build_date_says_which_switches_Xenia_takes(string text, bool changed) =>
        Assert.Equal(changed, XeniaBuild.HasChangedSwitches(Program(text)));

    [Fact]
    public void A_language_switch_with_no_value_does_not_take_the_next_switch_with_it() =>
        Assert.Equal("--vsync=false", XeniaBuild.FitArguments("--user_language --vsync=false", currentBuild: true));

    [Fact]
    public void Game_language_is_offered_only_for_a_Xenia_that_takes_it()
    {
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;

        Assert.True(xenia.LacksOption!(null, "language"));   // not installed: what gets installed is current
        Assert.True(xenia.LacksOption(Program("canary_experimental@60622f44f on Dec  2 2026"), "language"));
        Assert.False(xenia.LacksOption(Program("canary_experimental@02d2cb5cc on Mar 24 2026"), "language"));
        Assert.False(xenia.LacksOption(null, "vsync"));
    }

    [Fact]
    public void A_pack_that_cannot_be_put_in_place_is_reported_every_time_and_leaves_nothing_half_done()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetDirectoryName(Installed))!);
        File.WriteAllText(Path.GetDirectoryName(Installed)!, "a file where the content folder should be");

        for (int start = 0; start < 2; start++)
        {
            DlcInstallResult result = Install(whole: true);
            Assert.Equal(0, result.Installed);
            Assert.True(Assert.Single(result.Problems).Local);
        }
        Assert.Empty(Directory.GetFileSystemEntries(Content, ".installing-*"));
    }

    [Fact]
    public void A_switch_written_with_a_space_is_left_off_too() =>
        Assert.Equal("--vsync=false", XeniaBuild.FitArguments("--user_language 3 --vsync=false", currentBuild: true));

    [Fact]
    public async Task Starting_a_pack_install_asks_the_installed_Xenia_how_it_reads_packs()
    {
        LaunchContext ctx = Context(Program("canary_experimental@60622f44f on Dec  2 2026"));
        File.WriteAllBytes(Path.Combine(_root, "game.xex"), []);

        DlcInstallResult? result = await XeniaDlc.InstallAsync(ctx, Dlc, CancellationToken.None);

        Assert.Equal(1, result!.Installed);
        AssertWhole();
    }

    [Fact]
    public void Xenias_options_are_fitted_to_the_installed_build()
    {
        LaunchContext current = Context(Program("canary_experimental@60622f44f on Dec  2 2026"));

        Assert.Equal("--vsync=false", EmulatorCatalog.ById("xenia")!.FitOptions!(current, "--user_language=1 --vsync=false"));
    }

    private LaunchContext Context(string exe) => new()
    {
        RomPath = Path.Combine(_root, "game.xex"), InstallDir = _root, ExePath = exe, PlatformSlug = "xbox360",
        BiosFiles = [], Paths = new AppPaths(_root),
    };

    private string Program(string text)
    {
        // A file of its own each time: the date read is remembered by path, write time and size, and two builds written within
        // the same clock tick have all three alike.
        string exe = Path.Combine(_root, $"xenia_canary-{Guid.NewGuid():N}.exe");
        File.WriteAllBytes(exe, [.. new byte[500], .. Encoding.ASCII.GetBytes(text + ")\0"), .. new byte[500]]);
        return exe;
    }

    [Fact]
    public void A_missing_program_counts_as_an_older_Xenia() =>
        Assert.False(XeniaBuild.ReadsPackageFiles(Path.Combine(_root, "nothing.exe")));
}
