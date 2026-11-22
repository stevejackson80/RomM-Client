using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>A pad SDL did not know, which the app gave a mapping from the controller database, is described to the emulators too.</summary>
public sealed class PadMappingForEmulatorsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-padmap-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static GamepadInfo Pad(bool fromDatabase) => new("Odd Pad", GamepadFamily.Other, 0x1234, 0x5678, "03000000123400005678000000000000",
        "03000000123400005678000000000000,Odd Pad,a:b0,b:b1,platform:Windows,", 0, FromDatabase: fromDatabase);

    private EmulatorManager Manager() => new(new AppPaths(_root), new AppSettings(), EmulatorHost.Windows);

    [Fact]
    public void A_pad_from_the_database_is_written_to_a_mapping_file_that_SDL_is_told_about()
    {
        IReadOnlyDictionary<string, string> env = Manager().WithPadMapping(new Dictionary<string, string> { ["KEEP"] = "1" }, Pad(fromDatabase: true));

        Assert.Equal("1", env["KEEP"]);                                                   // what was already there stays
        string file = env["SDL_GAMECONTROLLERCONFIG_FILE"];
        Assert.Equal(Pad(true).Mapping, File.ReadAllText(file).Trim());                   // one line: this pad
    }

    [Fact]
    public void A_pad_SDL_already_knew_gets_nothing_so_its_behaviour_cannot_change()
    {
        Dictionary<string, string> before = new() { ["KEEP"] = "1" };
        IReadOnlyDictionary<string, string> env = Manager().WithPadMapping(before, Pad(fromDatabase: false));

        Assert.Same(before, env);
        Assert.False(File.Exists(Path.Combine(_root, "controller-mapping.txt")));
        Assert.Same(before, Manager().WithPadMapping(before, null));                      // no pad at all
    }

    [Fact]
    public void The_launch_context_carries_it_to_every_emulator_the_app_starts()
    {
        EmulatorManager manager = Manager();
        EmulatorRequirement req = manager.GetRequirement("genesis")!;
        string exe = Path.Combine(_root, "emulators", "retroarch", "retroarch.exe");

        LaunchContext withDatabasePad = manager.BuildContext(req, exe, Path.Combine(_root, "Game.md"), [], 1, Pad(fromDatabase: true));
        LaunchContext withKnownPad = manager.BuildContext(req, exe, Path.Combine(_root, "Game.md"), [], 1, Pad(fromDatabase: false));

        Assert.True(withDatabasePad.ProcessEnvironment.ContainsKey("SDL_GAMECONTROLLERCONFIG_FILE"));
        Assert.False(withKnownPad.ProcessEnvironment.ContainsKey("SDL_GAMECONTROLLERCONFIG_FILE"));
    }
}
