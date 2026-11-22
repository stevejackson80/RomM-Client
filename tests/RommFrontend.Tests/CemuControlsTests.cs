using System.Xml.Linq;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class CemuControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-cemuctl-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private static readonly GamepadInfo Ps4 = new("PS4 Controller", GamepadFamily.PlayStation, 0x54c, 0x9cc, "03008fe54c050000c405000000016800");

    private static Dictionary<string, int> Mappings(string xml) =>
        XDocument.Parse(xml).Descendants("controller").First().Descendants("entry").ToDictionary(e => e.Element("mapping")!.Value, e => int.Parse(e.Element("button")!.Value)).ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public void The_standard_profile_matches_the_one_Cemu_wrote_for_a_PS4_pad()
    {
        string xml = CemuControls.Profile(Ps4, new Dictionary<string, PadControl>(), EmulatorHost.Windows);
        XDocument doc = XDocument.Parse(xml);

        Assert.Equal("Wii U Pro Controller", doc.Root!.Element("type")!.Value);
        Assert.Equal("SDLController", doc.Descendants("api").Single().Value);
        Assert.Equal("0_03008fe54c050000c405000000016800", doc.Descendants("uuid").Single().Value);
        // The numbers Cemu itself wrote when a PS4 pad was mapped by hand (Home, which that profile left out, is the Guide button).
        Dictionary<string, int> expected = new()
        {
            ["1"] = 1, ["2"] = 0, ["3"] = 3, ["4"] = 2, ["5"] = 9, ["6"] = 10, ["7"] = 42, ["8"] = 43, ["9"] = 6, ["10"] = 4, ["11"] = 5,
            ["12"] = 11, ["13"] = 12, ["14"] = 13, ["15"] = 14, ["16"] = 7, ["17"] = 8,
            ["18"] = 45, ["19"] = 39, ["20"] = 44, ["21"] = 38, ["22"] = 47, ["23"] = 41, ["24"] = 46, ["25"] = 40,
        };
        Assert.Equal(expected.OrderBy(p => p.Key), Mappings(xml).OrderBy(p => p.Key));
    }

    [Fact]
    public void A_changed_control_moves_only_that_slot()
    {
        string xml = CemuControls.Profile(Ps4, new Dictionary<string, PadControl> { ["a"] = PadControl.South, ["zr"] = PadControl.RightShoulder }, EmulatorHost.Windows);
        Dictionary<string, int> map = Mappings(xml);
        Assert.Equal(0, map["1"]);      // A on the bottom button
        Assert.Equal(10, map["8"]);     // ZR on the right shoulder
        Assert.Equal(0, map["2"]);      // B is untouched
    }

    [Fact]
    public void A_pad_that_is_not_Xbox_style_is_named_by_its_own_guid()
    {
        GamepadInfo other = new("Other", GamepadFamily.Other, 1, 2, "03000000010000000200000000000000");
        Assert.Contains("<uuid>0_03000000010000000200000000000000</uuid>", CemuControls.Profile(other, new Dictionary<string, PadControl>(), EmulatorHost.Windows));
    }

    [Fact]
    public void An_Xbox_style_pad_on_Windows_uses_Cemus_XInput_input_which_needs_no_guid()
    {
        // Cemu's own SDL named the 8BitDo 0300f53e...7200; this app's SDL says 0300fa67...7801: only XInput avoids the mismatch.
        GamepadInfo pad = new("XInput Controller #2", GamepadFamily.Xbox, 0x2dc8, 0x3106, "0300fa67c82d00000631000014017801");
        string xml = CemuControls.Profile(pad, new Dictionary<string, PadControl>(), EmulatorHost.Windows);
        XDocument doc = XDocument.Parse(xml);
        Assert.Equal(["XInput", "SDLController"], doc.Descendants("api").Select(a => a.Value));   // XInput first, then SDL by GUID
        Assert.Equal("1", doc.Descendants("uuid").First().Value);   // the second XInput slot
        Dictionary<string, int> map = Mappings(xml);
        Assert.Equal(13, map["1"]);   // A: XInput's B (the right button)
        Assert.Equal(12, map["2"]);   // B: XInput's A (the bottom button)
        Assert.Equal(9, map["6"]);    // R: right shoulder
        Assert.Equal(0, map["12"]);   // D-pad up
        Assert.Equal(43, map["8"]);   // ZR: the trigger, numbered as for SDL
        Assert.Equal(39, map["18"]);  // left stick up: XInput's Y grows upwards, SDL's downwards
        Assert.Equal(45, map["19"]);  // left stick down
        Assert.Equal(41, map["22"]);  // right stick up
        Assert.Equal(44, map["20"]);  // left: sideways is numbered as for SDL
        Assert.Contains("<rumble>1</rumble>", xml);
        Assert.DoesNotContain("11", map.Keys);   // XInput does not report the Guide button
        Assert.Contains("<api>SDLController</api>", CemuControls.Profile(pad, new Dictionary<string, PadControl>(), EmulatorHost.Linux));   // not on Linux
    }

    [Fact]
    public void The_profile_is_written_for_the_pad_in_use_and_left_alone_without_one()
    {
        AppSettings settings = new();
        settings.SetControllerMode("wiiu", RommFrontend.Core.Controllers.ControllerMode.Custom);   // the emulator's own controls would write no profile at all
        EmulatorManager manager = new(new AppPaths(_root), settings, EmulatorHost.Windows);
        EmulatorRequirement req = manager.GetRequirement("wiiu")!;
        string exe = Path.Combine(_root, "emulators", "cemu", "Cemu.exe");
        string portable = Path.Combine(_root, "emulators", "cemu", "portable");
        EmulatorDefinition cemu = EmulatorCatalog.ById("cemu")!;

        cemu.Configure!(manager.BuildContext(req, exe, Path.Combine(_root, "g.wua"), [], 1));
        Assert.False(File.Exists(CemuControls.ProfilePath(portable)));

        cemu.Configure!(manager.BuildContext(req, exe, Path.Combine(_root, "g.wua"), [], 1, Ps4));
        Assert.Contains("0_03008fe54c050000c405000000016800", File.ReadAllText(CemuControls.ProfilePath(portable)));

        GamepadInfo other = new("Other", GamepadFamily.Other, 1, 2, "03000000010000000200000000000000");
        cemu.Configure!(manager.BuildContext(req, exe, Path.Combine(_root, "g.wua"), [], 1, other));
        Assert.Contains("0_03000000010000000200000000000000", File.ReadAllText(CemuControls.ProfilePath(portable)));   // follows the pad each time
    }

    [Fact]
    public void The_Wii_U_has_a_controller_of_its_own_that_the_controller_screen_offers()
    {
        Assert.True(PlatformControllers.HasOwn("wiiu"));
        Assert.True(ControllerSupport.Uses("cemu"));
        Assert.All(CemuControls.Buttons, b => Assert.NotNull(PlatformControllers.For("wiiu").Find(b.Slot)));
        Assert.Equal(CemuControls.Buttons.Length, PlatformControllers.For("wiiu").Slots.Count);
    }

    [Fact]
    public void A_fresh_Cemu_starts_with_sound_on_the_default_device_at_full_volume()
    {
        string portable = Path.Combine(_root, "p");
        CemuSetup.EnsureSettings(portable);
        XElement audio = XDocument.Load(CemuSetup.SettingsFile(portable)).Root!.Element("Audio")!;
        Assert.Equal("default", audio.Element("TVDevice")!.Value);
        Assert.Equal("100", audio.Element("TVVolume")!.Value);
    }

    [Fact]
    public void An_existing_file_with_no_sound_device_is_fixed_once_and_a_chosen_device_is_left_alone()
    {
        string portable = Path.Combine(_root, "p");
        Directory.CreateDirectory(portable);
        string file = CemuSetup.SettingsFile(portable);
        File.WriteAllText(file, "<content><Audio><TVDevice></TVDevice><TVVolume>20</TVVolume></Audio></content>");
        CemuSetup.EnsureSettings(portable);
        XElement audio = XDocument.Load(file).Root!.Element("Audio")!;
        Assert.Equal("default", audio.Element("TVDevice")!.Value);
        Assert.Equal("100", audio.Element("TVVolume")!.Value);

        File.WriteAllText(file, "<content><Audio><TVDevice>{abc}</TVDevice><TVVolume>20</TVVolume></Audio></content>");
        CemuSetup.EnsureSettings(portable);
        Assert.Equal("20", XDocument.Load(file).Root!.Element("Audio")!.Element("TVVolume")!.Value);   // the player's own choice

        File.WriteAllText(file, "<content><check_update>false</check_update></content>");   // written by an earlier version: no Audio at all
        CemuSetup.EnsureSettings(portable);
        Assert.Equal("default", XDocument.Load(file).Root!.Element("Audio")!.Element("TVDevice")!.Value);
    }

    [Fact]
    public void The_options_write_into_Cemus_settings()
    {
        EmulatorOption volume = EmulatorOptionCatalog.Cemu.First(o => o.Id == "volume");
        Assert.Equal("100", volume.DefaultValue);
        Assert.Contains(EmulatorOptionCatalog.Cemu, o => o.Id == "language");
        Assert.Contains(EmulatorOptionCatalog.Cemu, o => o.Id == "fps");
    }
}

public sealed class CemuGuidTests
{
    private static readonly GamepadInfo Ultimate = new("XInput Controller #1", GamepadFamily.Xbox, 0x2dc8, 0x3106, "0300fa67c82d00000631000014017801");

    [Fact]
    public void The_guids_Cemu_may_see_are_the_pads_own_and_the_ones_read_through_the_HID_driver()
    {
        // What the probe printed for this pad with XInput off (the raw HID driver, no driver tag), and for the PS4 and vJoy beside it.
        (int, int, string)[] seen = new[] { (0x054c, 0x05c4, "03008fe54c050000c405000000016800"), (0x2dc8, 0x3106, "0300f53ec82d00000631000000000000"), (0x1234, 0xbead, "030088bd34120000adbe000000000000") };
        Assert.Equal(["0300fa67c82d00000631000014017801", "0300f53ec82d00000631000000000000", "0300f53ec82d00000631000000007200"],
            CemuControls.CemuGuids(Ultimate, seen));
    }

    [Fact]
    public void A_pad_that_reads_the_same_either_way_is_listed_once()
    {
        GamepadInfo ps4 = new("PS4 Controller", GamepadFamily.PlayStation, 0x054c, 0x05c4, "03008fe54c050000c405000000016800");
        Assert.Equal(["03008fe54c050000c405000000016800"], CemuControls.CemuGuids(ps4, [(0x054c, 0x05c4, "03008fe54c050000c405000000016800")]));
        Assert.Equal(["03008fe54c050000c405000000016800"], CemuControls.CemuGuids(ps4, []));
    }

    [Fact]
    public void Every_guid_gets_its_own_controller_in_the_profile_and_each_carries_the_same_mapping()
    {
        IReadOnlyList<string> guids = CemuControls.CemuGuids(Ultimate, [(0x2dc8, 0x3106, "0300f53ec82d00000631000000000000")]);
        XDocument doc = XDocument.Parse(CemuControls.Profile(Ultimate, new Dictionary<string, PadControl>(), EmulatorHost.Windows, guids));
        Assert.Equal(3, doc.Descendants("controller").Count());     // the three SDL names; XInput is only the fallback when Cemu's GUID is not found
        Assert.DoesNotContain("XInput", doc.Descendants("api").Select(a => a.Value));
        Assert.Contains("0_0300f53ec82d00000631000000007200", doc.Descendants("uuid").Select(u => u.Value));
        Assert.All(doc.Descendants("rumble"), r => Assert.Equal("1", r.Value));
    }
}
