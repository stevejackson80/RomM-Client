using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for DuckStation controls.</summary>
public sealed class DuckStationControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-dsctl-" + Guid.NewGuid().ToString("N"));

    public DuckStationControlsTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static IEnumerable<string> Lines(string text, string section, string key)
    {
        bool inSection = false;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) inSection = line.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase);
            else if (inSection && line.StartsWith(key + " =", StringComparison.Ordinal)) yield return line[(key.Length + 2)..].Trim();
        }
    }

    private string Apply(string? existing = null)
    {
        string file = Path.Combine(_root, "settings.ini");
        if (existing is not null) File.WriteAllText(file, existing);
        IniFile ini = new(file);
        DuckStationControls.Apply(ini);
        ini.Save();
        return File.ReadAllText(file);
    }

    [Fact]
    public void A_fresh_install_gets_an_analog_pad_bound_to_the_first_two_gamepads()
    {
        string text = Apply();

        Assert.Equal(["AnalogController"], Lines(text, "Pad1", "Type"));
        Assert.Equal(["SDL-0/A", "SDL-1/A", "Keyboard/X"], Lines(text, "Pad1", "Cross"));
        Assert.Equal(["SDL-0/B", "SDL-1/B", "Keyboard/C"], Lines(text, "Pad1", "Circle"));
        Assert.Equal(["SDL-0/DPadUp", "SDL-1/DPadUp", "Keyboard/Up"], Lines(text, "Pad1", "Up"));
        Assert.Equal(["SDL-0/Start", "SDL-1/Start", "Keyboard/Return"], Lines(text, "Pad1", "Start"));
        Assert.Contains("SDL = true", text);
    }

    [Fact]
    public void Sticks_triggers_and_rumble_are_mapped_with_SDLs_own_names()
    {
        string text = Apply();

        Assert.Equal("SDL-0/-LeftX", Lines(text, "Pad1", "LLeft").First());
        Assert.Equal("SDL-0/+LeftX", Lines(text, "Pad1", "LRight").First());
        Assert.Equal("SDL-0/-LeftY", Lines(text, "Pad1", "LUp").First());     // SDL's Y axis grows downward
        Assert.Equal("SDL-0/+LeftY", Lines(text, "Pad1", "LDown").First());
        Assert.Equal("SDL-0/+LeftTrigger", Lines(text, "Pad1", "L2").First());
        Assert.Equal("SDL-0/+RightTrigger", Lines(text, "Pad1", "R2").First());
        Assert.Equal("SDL-0/LeftStick", Lines(text, "Pad1", "L3").First());
        Assert.Equal("SDL-0/LargeMotor", Lines(text, "Pad1", "LargeMotor").First());
        Assert.Equal("SDL-0/Guide", Lines(text, "Pad1", "Analog").First());
    }

    [Fact]
    public void The_same_names_serve_xbox_and_playstation_pads()
    {
        // DuckStation shows Cross/Circle for a DualShock but parses the Xbox-style names for every pad, so only these are written.
        string text = Apply();
        Assert.DoesNotContain("SDL-0/Cross", text);
        Assert.DoesNotContain("SDL-0/Options", text);
    }

    [Fact]
    public void Launching_again_does_not_add_the_bindings_a_second_time()
    {
        string first = Apply();
        string second = Apply(first);
        Assert.Equal(first, second);
        Assert.Equal(3, Lines(second, "Pad1", "Cross").Count());
    }

    [Fact]
    public void Controls_the_player_set_up_in_duckstation_are_left_alone()
    {
        string text = Apply("[Pad1]\nType = DigitalController\nCross = SDL-0/B\n");

        Assert.Equal(["SDL-0/B"], Lines(text, "Pad1", "Cross"));
        Assert.Equal(["DigitalController"], Lines(text, "Pad1", "Type"));
        Assert.Empty(Lines(text, "Pad1", "Circle"));
    }

    [Fact]
    public void Other_settings_in_the_file_survive()
    {
        string text = Apply("[Main]\nStartFullscreen = true\n\n[GPU]\nResolutionScale = 3\n");
        Assert.Contains("StartFullscreen = true", text);
        Assert.Contains("ResolutionScale = 3", text);
        Assert.Contains("[Pad1]", text);
    }

    [Fact]
    public void Launching_duckstation_writes_the_controls_into_its_settings()
    {
        string install = Path.Combine(_root, "install");
        Directory.CreateDirectory(install);
        LaunchContext ctx = new()
        {
            RomPath = "C:\\g\\Crash.chd", InstallDir = install, ExePath = Path.Combine(install, "duckstation.exe"), PlatformSlug = "psx",
            BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")), RomId = 3,
        };

        EmulatorCatalog.ById("duckstation")!.Configure!(ctx);

        string text = File.ReadAllText(Path.Combine(install, "settings.ini"));
        Assert.Equal(["SDL-0/A", "SDL-1/A", "Keyboard/X"], Lines(text, "Pad1", "Cross"));
        Assert.Contains("Card1Type = PerGameFileTitle", text);   // the rest of the setup is still there
        Assert.Contains("ConfirmPowerOff = false", text);          // closing the game does not ask for confirmation
    }
}
