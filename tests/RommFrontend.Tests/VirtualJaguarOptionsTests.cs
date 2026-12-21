using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for the Jaguar's Pro Controller buttons: the slots the player can change and the core option that makes the core read them.</summary>
public sealed class VirtualJaguarOptionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-jag-" + Guid.NewGuid().ToString("N"));

    public VirtualJaguarOptionsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string OptionsFile => Path.Combine(_root, "config", "Virtual Jaguar", "Virtual Jaguar.opt");

    [Fact]
    public void The_pad_lists_X_Y_and_Z_on_the_RetroPad_buttons_the_Pro_Controller_reads_and_Pause_and_Option_on_Select_and_Start()
    {
        PlatformController jaguar = PlatformControllers.For("jaguar");
        Assert.Equal(PadControl.North, jaguar.Find("x")!.Default);            // RetroPad X is the Pro X
        Assert.Equal(PadControl.LeftTrigger, jaguar.Find("l2")!.Default);     // RetroPad L2 is the Pro Y
        Assert.Equal(PadControl.RightTrigger, jaguar.Find("r2")!.Default);    // RetroPad R2 is the Pro Z
        Assert.Equal(["X", "Y", "Z"], new[] { "x", "l2", "r2" }.Select(id => jaguar.Find(id)!.Label));
        Assert.Equal("Pause", jaguar.Find("select")!.Label);                  // the core's RetroPad Select is Pause
        Assert.Equal("Option", jaguar.Find("start")!.Label);                  // and its Start is Option
    }

    [Fact]
    public void The_core_is_set_to_the_Pro_Controller_when_nothing_was_chosen()
    {
        VirtualJaguarOptions.Apply(_root);
        Assert.Contains("virtualjaguar_p1_device = \"pad_pro\"", File.ReadAllText(OptionsFile));
    }

    [Fact]
    public void Auto_becomes_the_Pro_Controller_and_the_players_other_settings_stay()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OptionsFile)!);
        File.WriteAllLines(OptionsFile, ["virtualjaguar_p1_device = \"auto\"", "virtualjaguar_widescreen = \"enabled\""]);
        VirtualJaguarOptions.Apply(_root);
        string text = File.ReadAllText(OptionsFile);
        Assert.Contains("virtualjaguar_p1_device = \"pad_pro\"", text);
        Assert.DoesNotContain("\"auto\"", text);
        Assert.Contains("virtualjaguar_widescreen = \"enabled\"", text);
    }

    [Theory]
    [InlineData("teamtap")]
    [InlineData("lightgun")]
    public void A_controller_type_the_player_picked_in_the_core_menu_is_left_alone(string chosen)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OptionsFile)!);
        File.WriteAllText(OptionsFile, $"virtualjaguar_p1_device = \"{chosen}\"\n");
        VirtualJaguarOptions.Apply(_root);
        Assert.Contains($"\"{chosen}\"", File.ReadAllText(OptionsFile));
        Assert.DoesNotContain("pad_pro", File.ReadAllText(OptionsFile));
    }
}
