using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class AzaharControlsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-azctl-" + Guid.NewGuid().ToString("N"));

    public AzaharControlsTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private string Apply(string? existing = null)
    {
        var file = Path.Combine(_root, "qt-config.ini");
        if (existing is not null) File.WriteAllText(file, existing);
        var ini = new IniFile(file);
        AzaharControls.Apply(ini);
        ini.Save();
        return File.ReadAllText(file);
    }

    private const string Pristine =
        "[Controls]\nprofile=0\nprofiles\\1\\name=Default\nprofiles\\1\\input_maptype=2\n" +
        "profiles\\1\\button_a=\"code:65,engine:keyboard\"\nprofiles\\1\\button_b=\"code:83,engine:keyboard\"\nprofiles\\size=1\n\n[UI]\nconfirmClose=true\n";

    [Fact]
    public void A_fresh_install_gets_a_complete_gamepad_profile()
    {
        var text = Apply();

        Assert.Contains("profiles\\size = 1", text);
        Assert.Contains("profiles\\1\\input_maptype = 0", text);               // "all controllers": no particular device
        Assert.Contains("profiles\\1\\button_a = \"api:controller,button:1,engine:sdl,maptype:all\"", text);
    }

    [Fact]
    public void Buttons_sit_where_they_do_on_the_3ds_not_by_name()
    {
        var text = Apply(Pristine);

        // 3DS A is the east button (SDL "B" = 1), 3DS B the south button (SDL "A" = 0): Azahar's own xinput layout.
        Assert.Contains("button_a = \"api:controller,button:1,", text);
        Assert.Contains("button_b = \"api:controller,button:0,", text);
        Assert.Contains("button_x = \"api:controller,button:3,", text);
        Assert.Contains("button_y = \"api:controller,button:2,", text);
        Assert.Contains("button_up = \"api:controller,button:11,", text);
        Assert.Contains("button_l = \"api:controller,button:9,", text);
        Assert.Contains("button_start = \"api:controller,button:6,", text);
        Assert.Contains("button_select = \"api:controller,button:4,", text);
    }

    [Fact]
    public void The_triggers_and_sticks_use_axes()
    {
        var text = Apply(Pristine);

        Assert.Contains("button_zl = \"api:controller,axis:4,direction:+,engine:sdl,maptype:all,threshold:0.500000\"", text);
        Assert.Contains("button_zr = \"api:controller,axis:5,direction:+,engine:sdl,maptype:all,threshold:0.500000\"", text);
        Assert.Contains("circle_pad = \"api:controller,axis_x:0,axis_y:1,deadzone:0.100000,engine:sdl,maptype:all\"", text);
        Assert.Contains("c_stick = \"api:controller,axis_x:2,axis_y:3,deadzone:0.100000,engine:sdl,maptype:all\"", text);
    }

    [Fact]
    public void The_exit_confirmation_is_turned_off()
    {
        var text = Apply(Pristine);
        Assert.Contains("confirmClose = false", text);
        Assert.Contains("confirmClose\\default = false", text);
    }

    [Fact]
    public void The_first_use_savestate_warning_is_switched_off_so_the_automatic_resume_cannot_freeze_on_a_dialog()
    {
        var text = Apply(Pristine + "saveStateWarning=true" + (char)10);
        Assert.Contains("saveStateWarning = false", text);
        Assert.Contains("saveStateWarning" + (char)92 + "default = false", text);
    }

    [Fact]
    public void Quick_save_and_load_get_keys_the_app_can_press()
    {
        var text = Apply(Pristine);
        const string bs = "\\";
        Assert.Contains($"Shortcuts{bs}Main%20Window{bs}Quick%20Save{bs}KeySeq = Ctrl+Shift+F5", text);
        Assert.Contains($"Shortcuts{bs}Main%20Window{bs}Quick%20Load{bs}KeySeq = Ctrl+Shift+F7", text);
        Assert.Equal([WindowKeys.Ctrl, WindowKeys.Shift, WindowKeys.F(5)], AzaharControls.QuickSaveChord);
        Assert.Equal(0x74, WindowKeys.F(5));     // F5 is virtual key 0x74
    }

    [Fact]
    public void Launching_again_changes_nothing()
    {
        var first = Apply(Pristine);
        Assert.Equal(first, Apply(first));
    }

    [Fact]
    public void Controls_the_player_set_up_themselves_are_kept_but_the_exit_confirmation_still_goes()
    {
        var custom = Pristine.Replace("button_a=\"code:65,engine:keyboard\"", "button_a=\"code:90,engine:keyboard\"");

        var text = Apply(custom);

        Assert.Contains("button_a=\"code:90,engine:keyboard\"", text);
        Assert.DoesNotContain("api:controller", text);
        Assert.Contains("confirmClose = false", text);
    }

    [Fact]
    public void Other_settings_survive()
    {
        var text = Apply(Pristine + "\n[Renderer]\nresolution_factor=3\n");
        Assert.Contains("resolution_factor=3", text);
    }

    [Fact]
    public void Launching_azahar_writes_the_controls_into_its_config()
    {
        var install = Path.Combine(_root, "azahar");
        Directory.CreateDirectory(install);
        var ctx = new LaunchContext
        {
            RomPath = "C:\\g\\Mario.3ds", InstallDir = install, ExePath = Path.Combine(install, "azahar.exe"), PlatformSlug = "3ds",
            BiosFiles = [], Paths = new AppPaths(Path.Combine(_root, "data")),
        };

        EmulatorCatalog.ById("azahar")!.Configure!(ctx);

        var text = File.ReadAllText(Path.Combine(install, "user", "config", "qt-config.ini"));
        Assert.Contains("api:controller", text);
        Assert.Contains("confirmClose = false", text);
    }
}
