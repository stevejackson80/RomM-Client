using System.Net;
using System.Text;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class DolphinTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-dolphin-" + Guid.NewGuid().ToString("N"));

    public DolphinTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string Feed = """
        {"shortrev":"2609b","artifacts":[
          {"system":"macOS","url":"https://dl.example/releases/2609b/dolphin-2609b-universal.dmg"},
          {"system":"Linux x64 (AppImage)","url":"https://dl.example/releases/2609b/dolphin-2609b-x64.AppImage"},
          {"system":"Linux x86_64 (Flatpak)","url":"https://dl.example/releases/2609b/dolphin-2609b-x86_64.flatpak"},
          {"system":"Linux arm64 (AppImage)","url":"https://dl.example/releases/2609b/dolphin-2609b-arm64.AppImage"},
          {"system":"Windows arm64","url":"https://dl.example/releases/2609b/dolphin-2609b-arm64.7z"},
          {"system":"Windows x64","url":"https://dl.example/releases/2609b/dolphin-2609b-x64.7z"}]}
        """;

    private sealed class FeedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Feed, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task One_feed_gives_the_windows_build_or_the_linux_appimage_for_the_system_asked_about()
    {
        using var http = new HttpClient(new FeedHandler());
        var dolphin = EmulatorCatalog.ById("dolphin")!;

        var (windowsUrl, windowsName) = await dolphin.SourceFor(EmulatorHost.Windows).ResolveAsync(http, default);
        var (linuxUrl, linuxName) = await dolphin.SourceFor(EmulatorHost.Linux).ResolveAsync(http, default);

        Assert.Equal("dolphin-2609b-x64.7z", windowsName);      // not the arm64 or macOS build
        Assert.Equal("dolphin-2609b-x64.AppImage", linuxName);   // not the arm64 AppImage or the Flatpak
        Assert.EndsWith("x64.7z", windowsUrl);
        Assert.EndsWith("x64.AppImage", linuxUrl);
    }

    [Fact]
    public void Dolphin_is_an_unpacked_appimage_on_linux_that_keeps_its_user_folder_in_the_install()
    {
        var dolphin = EmulatorCatalog.ById("dolphin")!;
        Assert.Equal("Dolphin.exe", dolphin.ExeNameFor(EmulatorHost.Windows));
        Assert.Equal("AppRun", dolphin.ExeNameFor(EmulatorHost.Linux));
        Assert.Contains(dolphin.Linux!.DataLinks!, l => l.Base == XdgBase.Config && l.Name == "dolphin-emu" && l.Target == "User/Config");
        Assert.Contains(dolphin.Linux.DataLinks!, l => l.Base == XdgBase.Data && l.Name == "dolphin-emu" && l.Target == "User");
        Assert.Equal("dolphin", EmulatorCatalog.ForPlatform("ngc", null, EmulatorHost.Linux)?.Id);
        Assert.Equal("dolphin", EmulatorCatalog.ForPlatform("wii", null, EmulatorHost.Linux)?.Id);
    }

    [Theory]
    [InlineData(false, GamepadFamily.Xbox, "Xbox Series X Controller", "XInput/0/Gamepad")]          // Windows: Xbox pads through XInput
    [InlineData(false, GamepadFamily.PlayStation, "DualSense Wireless Controller", "SDL/0/DualSense Wireless Controller")]
    [InlineData(false, GamepadFamily.Other, "8BitDo Pro 2", "SDL/0/8BitDo Pro 2")]
    [InlineData(true, GamepadFamily.Xbox, "Xbox 360 Controller", "SDL/0/Xbox 360 Controller")]          // Linux: always SDL, by name
    [InlineData(true, GamepadFamily.PlayStation, "PS5 Controller", "SDL/0/PS5 Controller")]
    public void The_pad_is_named_the_way_dolphin_reads_it(bool linux, GamepadFamily family, string name, string expected)
    {
        Assert.Equal(expected, DolphinControls.DeviceFor(new GamepadInfo(name, family), linux ? EmulatorHost.Linux : EmulatorHost.Windows));
    }

    private LaunchContext Context(GamepadInfo? pad, EmulatorHost host)
    {
        var paths = new AppPaths(_root);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, "game.iso"), InstallDir = Path.Combine(_root, "dolphin"), ExePath = Path.Combine(_root, "dolphin", "Dolphin.exe"),
            PlatformSlug = "ngc", BiosFiles = [], Paths = paths, Host = host, Gamepad = pad,
        };
    }

    [Fact]
    public void Gamecube_pad_one_is_mapped_to_the_connected_controller_with_dolphins_own_bindings()
    {
        var ctx = Context(new GamepadInfo("Xbox Series X Controller", GamepadFamily.Xbox), EmulatorHost.Windows);
        EmulatorCatalog.ById("dolphin")!.Configure!(ctx);

        var ini = new IniFile(Path.Combine(ctx.InstallDir, "User", "Config", "GCPadNew.ini"));
        Assert.Equal("XInput/0/Gamepad", ini.Get("GCPad1", "Device"));
        Assert.Equal("`Button A`", ini.Get("GCPad1", "Buttons/A"));
        Assert.Equal("`Shoulder R`", ini.Get("GCPad1", "Buttons/Z"));
        Assert.Equal("`Left Y+`", ini.Get("GCPad1", "Main Stick/Up"));
        Assert.Equal("`Pad N`", ini.Get("GCPad1", "D-Pad/Up"));
        Assert.Equal("`Trigger L`", ini.Get("GCPad1", "Triggers/L-Analog"));

        // the general settings are still written
        var general = new IniFile(Path.Combine(ctx.InstallDir, "User", "Config", "Dolphin.ini"));
        Assert.Equal("True", general.Get("Display", "Fullscreen"));
    }

    [Fact]
    public void With_no_controller_connected_an_existing_pad_mapping_is_left_alone()
    {
        var first = Context(new GamepadInfo("PS5 Controller", GamepadFamily.PlayStation), EmulatorHost.Linux);
        EmulatorCatalog.ById("dolphin")!.Configure!(first);

        var later = Context(null, EmulatorHost.Linux);
        EmulatorCatalog.ById("dolphin")!.Configure!(later);

        var ini = new IniFile(Path.Combine(later.InstallDir, "User", "Config", "GCPadNew.ini"));
        Assert.Equal("SDL/0/PS5 Controller", ini.Get("GCPad1", "Device"));
    }
}
