using System.Diagnostics;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for extra arguments.</summary>
public sealed class ExtraArgsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xargs-" + Guid.NewGuid().ToString("N"));
    public ExtraArgsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string platform) => new()
    {
        RomPath = Path.Combine(_root, "Game.rom"), InstallDir = _root, ExePath = Path.Combine(_root, "emu.exe"), PlatformSlug = platform,
        RomId = 1, BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows,
    };

    [Fact]
    public void Extra_arguments_are_tidied_stored_per_emulator_and_removed_when_emptied()
    {
        AppSettings settings = new();
        Assert.Equal("", settings.ExtraArgsFor("dolphin"));

        settings.SetExtraArgs("dolphin", "   --config=Dolphin.Core.CPUCore=1 \t -v  ");
        Assert.Equal("--config=Dolphin.Core.CPUCore=1 -v", settings.ExtraArgsFor("dolphin"));
        Assert.Equal("", settings.ExtraArgsFor("pcsx2"));          // each emulator has its own

        settings.SetExtraArgs("dolphin", "  ");
        Assert.Equal("", settings.ExtraArgsFor("dolphin"));
        Assert.DoesNotContain("dolphin", settings.ExtraArgs.Keys);   // nothing left in the file
        settings.SetExtraArgs("dolphin", null);
        Assert.Empty(settings.ExtraArgs);
    }

    [Fact]
    public void They_survive_a_restart()
    {
        string file = Path.Combine(_root, "settings.json");
        AppSettings settings = new();
        settings.SetExtraArgs("duckstation", "-nogui");
        new SettingsStore(file).Save(settings);
        Assert.Equal("-nogui", new SettingsStore(file).Load().ExtraArgsFor("duckstation"));
    }

    [Theory]
    [InlineData("azahar", "3ds")]    // takes only the LAST argument as the game
    [InlineData("rpcs3", "ps3")]
    [InlineData("melonds", "nds")]
    [InlineData("cemu", "wiiu")]
    public void Extra_arguments_come_before_the_game_so_an_emulator_that_wants_the_game_last_still_gets_it_last(string emulator, string platform)
    {
        AppSettings settings = new();
        settings.SetExtraArgs(emulator, "--my-option");
        EmulatorManager manager = new(new AppPaths(_root), settings);
        LaunchContext ctx = Context(platform);

        ProcessStartInfo psi = manager.BuildStartInfo(EmulatorCatalog.ById(emulator)!, ctx.ExePath, ctx);

        Assert.StartsWith("--my-option ", psi.Arguments);
        Assert.EndsWith(ctx.RomPath + "\"", psi.Arguments.TrimEnd());   // the game is still the last thing on the line
    }

    [Fact]
    public void Without_extra_arguments_the_command_line_is_the_emulators_own()
    {
        EmulatorManager manager = new(new AppPaths(_root), new AppSettings());
        LaunchContext ctx = Context("3ds");
        EmulatorDefinition azahar = EmulatorCatalog.ById("azahar")!;
        Assert.Equal(azahar.BuildArguments(ctx), manager.BuildStartInfo(azahar, ctx.ExePath, ctx).Arguments);
    }

    [Fact]
    public void Text_inside_quotes_keeps_its_spaces_when_the_arguments_are_tidied()
    {
        Assert.Equal("--a --b", AppSettings.TidyArguments("  --a    --b  "));
        Assert.Equal("""--config="C:\My Games\x  y.ini" -v""", AppSettings.TidyArguments("""--config="C:\My Games\x  y.ini"    -v"""));
        Assert.Equal("-a \"one two", AppSettings.TidyArguments("-a   \"one two"));            // an unfinished quote keeps the rest as typed
        Assert.Equal("", AppSettings.TidyArguments("   "));
    }

    [Fact]
    public void A_quoted_argument_reaches_the_emulators_command_line_unchanged_with_the_game_still_last()
    {
        AppSettings settings = new();
        settings.SetExtraArgsForGame(1, "azahar", """--config="C:\My Games\a  b.ini" """);
        EmulatorManager manager = new(new AppPaths(_root), settings);
        LaunchContext ctx = Context("3ds");

        ProcessStartInfo psi = manager.BuildStartInfo(EmulatorCatalog.ById("azahar")!, ctx.ExePath, ctx);

        Assert.StartsWith("""--config="C:\My Games\a  b.ini" """, psi.Arguments);
        Assert.EndsWith(ctx.RomPath + "\"", psi.Arguments.TrimEnd());
    }
}
