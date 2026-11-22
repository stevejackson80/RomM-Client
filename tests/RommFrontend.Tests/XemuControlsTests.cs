using RommFrontend.Core.Controllers;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>xemu's mappings, in the form xemu itself writes them: one inline array in the [input] table.</summary>
public sealed class XemuControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-xemu-" + Guid.NewGuid().ToString("N"));

    public XemuControlsTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string MyGuid = "0300fa67c82d00000631000014017801";
    private static readonly GamepadInfo Pad = new("XInput Controller", GamepadFamily.Xbox, 0x2DC8, 0x3106, MyGuid, "");

    // The [input] table exactly as xemu left it after the player swapped Back and Start.
    private const string Swapped =
        "[general]\nshow_welcome = false\n\n[input]\nauto_bind = false\ngamepad_mappings = [\n" +
        "    { gamepad_id = '0300fa67c82d00000631000014017801', controller_mapping = { back = 6, start = 4}},\n" +
        "    { gamepad_id = '03008fe54c050000c405000000016800'},\n" +
        "    { gamepad_id = '0500b7e67e050000192000000000680c'}\n    ]\n\n[display]\nx = 1\n";

    private LaunchContext With(AppSettings settings, bool restore = false) => new()
    {
        RomPath = Path.Combine(_root, "game.iso"), InstallDir = Path.Combine(_root, "emu"), ExePath = Path.Combine(_root, "emu", "xemu.exe"),
        PlatformSlug = "xbox", BiosFiles = [], Paths = new AppPaths(_root), Host = EmulatorHost.Windows, Gamepad = Pad,
        Controls = ControllerMap.For(settings, Pad, "xbox"), Toggles = ControllerMap.Toggles(settings, Pad, "xbox"),
        ControlsCustomised = ControllerMap.Changed(settings, Pad, "xbox") > 0, ControlsRestore = restore,
    };

    private string Run(AppSettings settings, string? existing, bool restore = false)
    {
        LaunchContext ctx = With(settings, restore);
        Directory.CreateDirectory(ctx.InstallDir);
        string file = Path.Combine(ctx.InstallDir, "xemu.toml");
        if (existing is not null) File.WriteAllText(file, existing);
        XemuControls.Apply(ctx);
        return File.ReadAllText(file);
    }

    private static AppSettings Choose(params (string Slot, PadControl Control)[] choices)
    {
        AppSettings s = new();
        foreach ((string? slot, PadControl control) in choices) s.SetControllerChoice(Pad.Key, Pad.Name, "xbox", slot, control);
        return s;
    }

    [Fact]
    public void Swapping_two_buttons_writes_only_the_values_that_differ_from_xemus_defaults()
    {
        string text = Run(Choose(("back", PadControl.Start), ("start", PadControl.Back)), "[general]\nshow_welcome = false\n");
        Assert.Contains("[general]", text);
        Assert.Contains("[input]", text);
        Assert.Contains($"{{ gamepad_id = '{MyGuid}', controller_mapping = {{ back = 6, start = 4 }} }}", text);
        Assert.DoesNotContain("[[", text);
        Assert.DoesNotContain("a = 0", text);   // the defaults are not written
    }

    [Fact]
    public void A_stick_switch_is_written_as_an_inversion()
    {
        AppSettings settings = Choose(("xa", PadControl.East));
        settings.SetControllerToggle(Pad.Key, Pad.Name, "xbox", "invert_left_y", true);
        string text = Run(settings, null);
        Assert.Contains("controller_mapping = { a = 1, invert_axis_left_y = true }", text);
    }

    [Fact]
    public void Putting_the_buttons_back_removes_the_swap_from_the_file_xemu_wrote_and_leaves_other_pads_alone()
    {
        string text = Run(new AppSettings(), Swapped, restore: true);
        Assert.DoesNotContain("back = 6", text);
        Assert.DoesNotContain("start = 4", text);
        Assert.Contains($"{{ gamepad_id = '{MyGuid}' }}", text);                       // the pad is still known to xemu
        Assert.Contains("{ gamepad_id = '03008fe54c050000c405000000016800'}", text);    // the others exactly as they were
        Assert.Contains("{ gamepad_id = '0500b7e67e050000192000000000680c'}", text);
        Assert.Contains("[display]", text);
        Assert.Contains("x = 1", text);
        Assert.Equal(1, text.Split("gamepad_mappings").Length - 1);
    }

    [Fact]
    public void Changing_the_buttons_again_replaces_the_pads_entry_in_place()
    {
        string text = Run(Choose(("xa", PadControl.East)), Swapped);
        Assert.Contains($"{{ gamepad_id = '{MyGuid}', controller_mapping = {{ a = 1 }} }}", text);
        Assert.DoesNotContain("back = 6", text);
        Assert.Equal(1, text.Split(MyGuid).Length - 1 - 1);   // one entry (the other occurrence is the port binding)
        Assert.True(text.IndexOf(MyGuid, StringComparison.Ordinal) < text.IndexOf("03008fe54c050000c405000000016800", StringComparison.Ordinal));   // still first
    }

    [Fact]
    public void An_entry_written_by_an_earlier_version_as_a_table_is_folded_into_the_inline_array()
    {
        string legacy = "[input]\nauto_bind = true\n\n[[input.gamepad_mappings]]\ngamepad_id = \"0500b7e67e050000192000000000680c\"\nenable_rumble = false\n\n" +
                     "[input.gamepad_mappings.controller_mapping]\na = 1\n\n[display]\ny = 2\n";
        string text = Run(Choose(("xa", PadControl.East)), legacy);
        Assert.DoesNotContain("[[input.gamepad_mappings]]", text);
        Assert.DoesNotContain("[input.gamepad_mappings.controller_mapping]", text);
        Assert.Contains("gamepad_mappings = [", text);
        Assert.Contains("{ gamepad_id = '0500b7e67e050000192000000000680c', enable_rumble = false }", text);   // another pad's id and rumble kept
        Assert.Contains($"controller_mapping = {{ a = 1 }}", text);
        Assert.Contains("[display]", text);
    }

    [Fact]
    public void A_pads_rumble_setting_is_kept_when_its_mapping_changes()
    {
        string text = Run(Choose(("start", PadControl.Back)), $"[input]\ngamepad_mappings = [\n    {{ gamepad_id = '{MyGuid}', enable_rumble = false }}\n    ]\n");
        Assert.Contains($"{{ gamepad_id = '{MyGuid}', enable_rumble = false, controller_mapping = {{ start = 4 }} }}", text);
    }

    [Fact]
    public void A_stale_swap_is_cleared_at_launch_even_with_nothing_to_undo_because_the_screen_is_the_source_of_truth()
    {
        // the file still holds a swap although the app has no record of having written it (the controls were reset in an earlier session)
        string text = Run(new AppSettings(), Swapped);
        Assert.DoesNotContain("controller_mapping", text);
        Assert.Contains($"{{ gamepad_id = '{MyGuid}' }}", text);
        Assert.Contains("{ gamepad_id = '03008fe54c050000c405000000016800'}", text);   // other pads untouched
    }

    [Fact]
    public void A_pad_xemu_does_not_know_yet_gets_no_entry_when_the_layout_is_standard()
    {
        string text = Run(new AppSettings(), "[general]\nx = 1\n");
        Assert.DoesNotContain("gamepad_mappings", text);
    }

    [Fact]
    public void Auto_bind_is_off_and_only_the_pad_in_use_is_bound()
    {
        string text = Run(new AppSettings(), "[input]\nauto_bind = true\n\n[input.bindings]\nport1 = \"keyboard\"\nport2 = \"someotherpad\"\n");
        IniFile toml = new(Path.Combine(_root, "emu", "xemu.toml"));
        Assert.Equal("false", toml.Get("input", "auto_bind"));
        Assert.Equal($"\"{MyGuid}\"", toml.Get("input.bindings", "port1"));
        Assert.Equal("\"\"", toml.Get("input.bindings", "port2"));
        Assert.Equal("\"\"", toml.Get("input.bindings", "port4"));
        Assert.DoesNotContain("gamepad_mappings", text);
    }

    [Fact]
    public void Nothing_is_written_when_no_pad_is_connected()
    {
        LaunchContext ctx = With(new AppSettings());
        LaunchContext none = new()
        {
            RomPath = ctx.RomPath, InstallDir = ctx.InstallDir, ExePath = ctx.ExePath, PlatformSlug = "xbox", BiosFiles = [], Paths = ctx.Paths,
            Host = ctx.Host, Gamepad = new GamepadInfo("None", GamepadFamily.Other),
        };
        Directory.CreateDirectory(none.InstallDir);
        string file = Path.Combine(none.InstallDir, "xemu.toml");
        File.WriteAllText(file, "[input]\nauto_bind = true\n");
        XemuControls.Apply(none);
        Assert.Equal("[input]\nauto_bind = true\n", File.ReadAllText(file));
    }
}
