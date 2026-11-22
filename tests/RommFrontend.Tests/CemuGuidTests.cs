using System.Xml.Linq;
using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;

namespace RommFrontend.Tests;

/// <summary>Tests for Cemu GUID.</summary>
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
