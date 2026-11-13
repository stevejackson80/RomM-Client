using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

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
        var settings = new AppSettings();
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
        var file = Path.Combine(_root, "settings.json");
        var settings = new AppSettings();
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
        var settings = new AppSettings();
        settings.SetExtraArgs(emulator, "--my-option");
        var manager = new EmulatorManager(new AppPaths(_root), settings);
        var ctx = Context(platform);

        var psi = manager.BuildStartInfo(EmulatorCatalog.ById(emulator)!, ctx.ExePath, ctx);

        Assert.StartsWith("--my-option ", psi.Arguments);
        Assert.EndsWith(ctx.RomPath + "\"", psi.Arguments.TrimEnd());   // the game is still the last thing on the line
    }

    [Fact]
    public void Without_extra_arguments_the_command_line_is_the_emulators_own()
    {
        var manager = new EmulatorManager(new AppPaths(_root), new AppSettings());
        var ctx = Context("3ds");
        var azahar = EmulatorCatalog.ById("azahar")!;
        Assert.Equal(azahar.BuildArguments(ctx), manager.BuildStartInfo(azahar, ctx.ExePath, ctx).Arguments);
    }

    [Fact]
    public void The_on_screen_keyboard_can_type_the_equals_sign_options_need()
    {
        var keys = System.Text.RegularExpressions.Regex.Matches(
            File.ReadAllText(FindFile("OnScreenKeyboard.cs")), "Chars\\(\"([^\"]+)\"\\)").Select(m => m.Groups[1].Value);
        var all = string.Concat(keys);
        foreach (var c in "-=./:_") Assert.Contains(c, all);
    }

    private static string FindFile(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var hit = Path.Combine(dir.FullName, "src", "RommFrontend.Desktop", "Views", name);
            if (File.Exists(hit)) return hit;
        }
        throw new FileNotFoundException(name);
    }
}
