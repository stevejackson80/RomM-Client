using RommFrontend.Core.Controllers;

namespace RommFrontend.Tests;

/// <summary>Tests for controller database.</summary>
public sealed class ControllerDbTests
{
    private const string Sample = """
        # Game Controller DB
        # Windows
        030000004c050000c405000000000000,PS4 Controller,a:b1,b:b2,back:b8,dpdown:h0.4,dpleft:h0.8,dpright:h0.2,dpup:h0.1,guide:b12,leftshoulder:b4,leftstick:b10,lefttrigger:a3,leftx:a0,lefty:a1,misc1:b13,rightshoulder:b5,rightstick:b11,righttrigger:a4,rightx:a2,righty:a5,start:b9,touchpad:b13,x:b0,y:b3,platform:Windows,
        03000000c82d00000631000014010000,8BitDo Ultimate,a:b0,b:b1,x:b3,y:b4,back:b6,start:b7,leftx:a0,lefty:a1,platform:Windows,
        # Linux
        03000000c82d00000631000014010000,8BitDo Ultimate Linux,a:b0,b:b1,platform:Linux,
        """;

    private static readonly ControllerDb Db = ControllerDb.Parse(Sample);

    [Fact]
    public void Entries_are_read_and_comments_skipped()
    {
        Assert.Equal(3, Db.Count);
    }

    [Fact]
    public void A_guid_with_a_real_crc_still_finds_the_entry_whose_crc_is_zero()
    {
        KnownController? found = Db.Find("0300fa674c050000c405000000016800", "Windows");
        Assert.NotNull(found);
        Assert.Equal("PS4 Controller", found!.Name);
        Assert.True(found.Exact);
    }

    [Fact]
    public void The_entry_for_this_system_wins()
    {
        Assert.Equal("8BitDo Ultimate", Db.Find("03000000c82d00000631000014010000", "Windows")!.Name);
        Assert.Equal("8BitDo Ultimate Linux", Db.Find("03000000c82d00000631000014010000", "Linux")!.Name);
    }

    [Fact]
    public void A_different_version_of_the_same_usb_pad_is_a_guess()
    {
        KnownController? found = Db.Find("0300fa67c82d00000631000099997801", "Windows");   // the version and driver bytes differ and are ignored
        Assert.NotNull(found);
        Assert.Equal("8BitDo Ultimate", found!.Name);
        Assert.True(found.Exact);
    }

    [Fact]
    public void A_pad_with_only_the_same_usb_ids_is_found_but_marked_not_exact()
    {
        KnownController? found = Db.Find("0500fa67c82d00000631000014010000", "Windows");   // the same pad over Bluetooth: another bus
        Assert.NotNull(found);
        Assert.Equal("8BitDo Ultimate", found!.Name);
        Assert.False(found.Exact);
    }

    [Fact]
    public void The_driver_bytes_are_ignored_before_the_version_so_sibling_models_are_not_mixed_up()
    {
        // The real 8BitDo Ultimate: version 1401, driver bytes 7801. The built-in database also has an 8BitDo Adapter 2 (version 0001).
        KnownController? found = ControllerDb.Default.Find("0300fa67c82d00000631000014017801", "Windows");
        Assert.NotNull(found);
        Assert.Equal("8BitDo Ultimate", found!.Name);
        Assert.True(found.Exact);
    }

    [Fact]
    public void The_display_name_is_the_databases_when_the_pad_is_known_exactly_and_the_systems_otherwise()
    {
        Assert.Equal("8BitDo Ultimate", ControllerDb.DisplayName("XInput Controller #1", "0300fa67c82d00000631000014017801"));
        Assert.Equal("Whatever", ControllerDb.DisplayName("Whatever", "03000000123400005678000000000000"));
        Assert.Equal("Whatever", ControllerDb.DisplayName("Whatever", ""));
    }

    [Fact]
    public void The_mapping_given_to_SDL_carries_the_pads_own_guid_and_only_comes_from_an_exact_match()
    {
        string? line = Db.SdlMappingFor("0300fa674c050000c405000000016800", "Windows");        // a PS4 pad with a real CRC and driver bytes
        Assert.NotNull(line);
        Assert.StartsWith("0300fa674c050000c405000000016800,PS4 Controller,a:b1,", line);   // its GUID, not the entry's
        Assert.EndsWith("platform:Windows,", line);
        Assert.Null(Db.SdlMappingFor("0500fa67c82d00000631000014010000", "Windows"));        // the same USB ids over another bus is only a guess: not used
        Assert.Null(Db.SdlMappingFor("03000000123400005678000000000000", "Windows"));        // not in the database
    }

    [Fact]
    public void An_unknown_pad_and_a_bad_guid_find_nothing()
    {
        Assert.Null(Db.Find("03000000123400005678000000000000", "Windows"));
        Assert.Null(Db.Find("nonsense", "Windows"));
        Assert.Null(Db.Find("", "Windows"));
    }

    [Fact]
    public void The_controls_come_from_the_mapping_keys_and_extras_are_listed_apart()
    {
        KnownController ps4 = Db.Find("030000004c050000c405000000000000", "Windows")!;
        Assert.Contains(PadControl.South, ps4.Controls);
        Assert.Contains(PadControl.LeftTrigger, ps4.Controls);
        Assert.Contains(PadControl.RightStickUp, ps4.Controls);
        Assert.Contains(PadControl.DPadLeft, ps4.Controls);
        Assert.Equal(PadControls.All.Count, ps4.Controls.Count);
        Assert.Contains("touchpad", ps4.Extras);
        Assert.DoesNotContain("platform", ps4.MappedKeys);

        KnownController small = Db.Find("03000000c82d00000631000014010000", "Windows")!;
        Assert.DoesNotContain(PadControl.LeftTrigger, small.Controls);
        Assert.Contains(PadControl.LeftStickLeft, small.Controls);
        Assert.DoesNotContain(PadControl.RightStickUp, small.Controls);
    }

    [Fact]
    public void The_built_in_snapshot_is_loaded_and_knows_common_pads()
    {
        Assert.True(ControllerDb.Default.Count > 1000);
        KnownController? ps4 = ControllerDb.Default.Find("030000004c050000c405000000000000", "Windows");
        Assert.NotNull(ps4);
        Assert.Contains("PS4", ps4!.Name);
        Assert.Contains(PadControl.South, ps4.Controls);
    }

    [Fact]
    public void A_capture_says_which_controls_the_database_says_are_not_on_the_pad()
    {
        KnownController small = Db.Find("03000000c82d00000631000014010000", "Windows")!;
        PadDetails details = new("Pad", small.Guid, 0x2DC8, 0x3106, 0x114, true, "Xbox One", 0, 8, 2, 0, "", "SDL 3", small);
        ControllerCapture capture = new(details);
        capture.Update(new PadSnapshot(new HashSet<PadControl> { PadControl.South }, new short[6], [], [], []), TimeSpan.Zero);
        capture.Update(PadSnapshot.Empty, TimeSpan.FromSeconds(1));
        Assert.True(capture.AbsentPerDatabase(PadControl.LeftTrigger));
        Assert.Equal(1, capture.ExpectedSeen);
        string text = capture.ReportText();
        Assert.Contains("Known as: 8BitDo Ultimate", text);
        Assert.Contains("Left trigger: not on this pad (per the database)", text);
        Assert.Contains("Bottom button: pressed 1 time(s)", text);
    }

    [Fact]
    public void A_capture_for_a_pad_not_in_the_database_expects_every_control()
    {
        PadDetails details = new("Pad", "03000000123400005678000000000000", 1, 2, 3, true, "", 0, 1, 1, 0, "", "SDL 3");
        ControllerCapture capture = new(details);
        Assert.Equal(ControllerCapture.ControlsTotal, capture.ControlsExpected);
        Assert.Contains("Not in the controller database.", capture.ReportText());
        Assert.Contains("NOT SEEN", capture.ReportText());
    }
}
