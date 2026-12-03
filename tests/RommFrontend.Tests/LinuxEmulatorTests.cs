using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>The Linux side of emulator setup, exercised by describing a Linux host so it runs the same on any system.</summary>
public sealed class LinuxEmulatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-linux-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public LinuxEmulatorTests()
    {
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private EmulatorManager Manager(EmulatorHost host, AppSettings? settings = null) => new(_paths, settings ?? new AppSettings(), host);

    // ------------------------------------------------------------------ which emulator plays what

    [Theory]
    [InlineData("nes")]
    [InlineData("snes")]
    [InlineData("genesis")]
    [InlineData("gba")]
    [InlineData("n64")]
    [InlineData("sega32")]
    public void On_linux_the_retro_consoles_are_played_with_retroarch(string platform)
    {
        Assert.Equal("retroarch", EmulatorCatalog.ForPlatform(platform, null, EmulatorHost.Linux)?.Id);
    }

    [Theory]
    [InlineData("psx", "duckstation")]
    [InlineData("ps2", "pcsx2")]
    [InlineData("psp", "ppsspp")]
    [InlineData("nds", "melonds")]
    [InlineData("3ds", "azahar")]
    [InlineData("wiiu", "cemu")]
    [InlineData("xbox", "xemu")]
    [InlineData("ps3", "rpcs3")]
    [InlineData("ngc", "dolphin")]
    [InlineData("wii", "dolphin")]
    [InlineData("xbox360", "xenia")]
    public void On_linux_the_consoles_with_a_standalone_appimage_use_it(string platform, string emulator)
    {
        Assert.Equal(emulator, EmulatorCatalog.ForPlatform(platform, null, EmulatorHost.Linux)?.Id);
    }

    [Fact]
    public void Every_emulator_in_the_catalog_has_a_linux_build_now()
    {
        Assert.All(EmulatorCatalog.Standalone, e => Assert.True(e.IsAvailableOn(EmulatorHost.Linux), e.Id));
    }

    [Fact]
    public void Xenia_on_linux_is_the_current_appimage_told_to_keep_its_data_in_the_install()
    {
        EmulatorDefinition xenia = EmulatorCatalog.ById("xenia")!;
        Assert.Equal("AppRun", xenia.ExeNameFor(EmulatorHost.Linux));
        Assert.NotNull(xenia.Linux!.AppImage);
        Assert.Equal("xenia-canary/xenia-canary", ((GitHubAsset)xenia.Linux.Source).Repo);
        Regex pattern = new(((GitHubAsset)xenia.Linux.Source).AssetPattern);
        Assert.Matches(pattern, "xenia_canary_linux.AppImage");
        Assert.DoesNotMatch(pattern, "xenia_canary_windows.7z");
        Assert.Equal("xenia-canary/xenia-canary", ((GitHubAsset)xenia.Source).Repo);
        Assert.Matches(((GitHubAsset)xenia.Source).AssetPattern, "xenia_canary_windows.7z");

        // Told outright where to keep its files: from APPDIR alone it falls back to ~/.local/share/Xenia when a parent of the
        // install is a link.
        LaunchContext ctx = new()
        {
            RomPath = "game.xex", InstallDir = "/some where/xenia", ExePath = "/some where/xenia/AppRun", PlatformSlug = "xbox360",
            BiosFiles = [], Paths = new AppPaths(Path.GetTempPath()), Host = EmulatorHost.Linux,
        };
        Assert.Contains("--storage_root=\"/some where/xenia\"", xenia.BuildArguments(ctx));
        Assert.DoesNotContain("--storage_root", xenia.BuildArguments(new LaunchContext
        {
            RomPath = "game.xex", InstallDir = "C:/xenia", ExePath = "C:/xenia/xenia_canary.exe", PlatformSlug = "xbox360",
            BiosFiles = [], Paths = new AppPaths(Path.GetTempPath()), Host = EmulatorHost.Windows,
        }));
    }

    [Fact]
    public void Every_standalone_linux_build_is_an_unpacked_appimage_that_keeps_its_data_in_the_install()
    {
        foreach (EmulatorDefinition? e in EmulatorCatalog.Standalone.Where(e => e.Linux is not null && e.Id != "xenia"))   // Xenia needs no folders redirected
        {
            Assert.Equal("AppRun", e.ExeNameFor(EmulatorHost.Linux));
            Assert.NotNull(e.Linux!.AppImage);
            Assert.NotEmpty(e.Linux.DataLinks!);   // nothing may be written to the player's own home folder
        }
    }

    // ------------------------------------------------------------------ keeping an emulator's data in its install

    [LinuxFact]
    public void An_emulators_own_folders_are_linked_into_its_install_and_the_xdg_variables_point_at_them()
    {
        EmulatorManager manager = Manager(EmulatorHost.Linux);
        string install = Path.Combine(_root, "emulators", "azahar");
        Directory.CreateDirectory(install);
        EmulatorDefinition azahar = EmulatorCatalog.ById("azahar")!;

        manager.PrepareLinuxData(azahar, install);
        manager.PrepareLinuxData(azahar, install);   // repeating is harmless

        DirectoryInfo configLink = new(Path.Combine(install, ".xdg", "config", "azahar-emu"));
        DirectoryInfo dataLink = new(Path.Combine(install, ".xdg", "data", "azahar-emu"));
        Assert.Equal(Path.Combine(install, "user", "config"), Path.GetFullPath(configLink.LinkTarget!));
        Assert.Equal(Path.Combine(install, "user"), Path.GetFullPath(dataLink.LinkTarget!));

        // what the emulator writes through its own folder lands where the rest of the app looks for it
        File.WriteAllText(Path.Combine(configLink.FullName, "qt-config.ini"), "x");
        Assert.True(File.Exists(Path.Combine(install, "user", "config", "qt-config.ini")));

        IReadOnlyDictionary<string, string> env = manager.LinuxEnvironment(azahar, install);
        Assert.Equal(Path.Combine(install, ".xdg", "config"), env["XDG_CONFIG_HOME"]);
        Assert.Equal(Path.Combine(install, ".xdg", "data"), env["XDG_DATA_HOME"]);
        Assert.Equal(Path.Combine(install, ".xdg", "home"), env["HOME"]);   // nothing is written to the player's own home folder
        Assert.True(Directory.Exists(env["HOME"]));
    }

    [LinuxFact]
    public void A_link_to_the_install_itself_does_not_confuse_finding_the_program()
    {
        EmulatorManager manager = Manager(EmulatorHost.Linux);
        EmulatorDefinition duck = EmulatorCatalog.ById("duckstation")!;
        string install = manager.InstallDir(duck);
        Directory.CreateDirectory(Path.Combine(install, "usr", "bin"));
        File.WriteAllText(Path.Combine(install, "usr", "bin", "AppRun"), "");

        manager.PrepareLinuxData(duck, install);   // .xdg/data/duckstation -> the install folder: a loop if it were followed

        Assert.Equal(Path.Combine(install, "usr", "bin", "AppRun"), manager.FindExe(duck));
    }

    [LinuxFact]
    public void Nested_names_and_windows_hosts_are_handled()
    {
        string install = Path.Combine(_root, "emulators", "xemu");
        Directory.CreateDirectory(install);
        Manager(EmulatorHost.Linux).PrepareLinuxData(EmulatorCatalog.ById("xemu")!, install);
        Assert.NotNull(new DirectoryInfo(Path.Combine(install, ".xdg", "data", "xemu", "xemu")).LinkTarget);

        string windowsInstall = Path.Combine(_root, "emulators", "win");
        Directory.CreateDirectory(windowsInstall);
        Manager(EmulatorHost.Windows).PrepareLinuxData(EmulatorCatalog.ById("xemu")!, windowsInstall);
        Assert.False(Directory.Exists(Path.Combine(windowsInstall, ".xdg")));   // Windows is left alone
        Assert.Empty(Manager(EmulatorHost.Windows).LinuxEnvironment(EmulatorCatalog.ById("xemu")!, windowsInstall));
    }

    [Fact]
    public void Retroarch_on_linux_is_the_unpacked_appimage_and_windows_keeps_its_own()
    {
        EmulatorDefinition ra = EmulatorCatalog.RetroArch;
        Assert.Equal("AppRun", ra.ExeNameFor(EmulatorHost.Linux));
        Assert.Equal("RetroArch-Linux-x86_64.AppImage", ra.Linux!.AppImage);
        Assert.Equal("retroarch.exe", ra.ExeNameFor(EmulatorHost.Windows));
        Assert.Equal(new LibretroStable("linux"), ra.SourceFor(EmulatorHost.Linux));   // libretro's stable release, not the nightly build
        Assert.Equal(new LibretroStable("windows"), ra.SourceFor(EmulatorHost.Windows));
        Assert.Equal("~190 MB", ra.ApproxSizeFor(EmulatorHost.Linux));
    }

    // ------------------------------------------------------------------ cores

    [Fact]
    public void Cores_come_from_the_matching_buildbot_folder_with_the_right_extension()
    {
        Assert.Equal("linux", EmulatorHost.Linux.BuildbotFolder);
        Assert.Equal("windows", EmulatorHost.Windows.BuildbotFolder);
        Assert.Equal("so", EmulatorHost.Linux.LibraryExtension);
        Assert.Equal("dll", EmulatorHost.Windows.LibraryExtension);
    }

    [Fact]
    public void An_install_is_recognised_by_the_program_and_a_dot_so_core()
    {
        EmulatorManager linux = Manager(EmulatorHost.Linux);
        EmulatorDefinition ra = EmulatorCatalog.RetroArch;
        Assert.False(linux.GetRequirement("nes")!.Installed);

        string dir = linux.InstallDir(ra);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "AppRun"), "x");
        Assert.False(linux.GetRequirement("nes")!.Installed);                   // the program is there but not the NES core

        Directory.CreateDirectory(Path.Combine(dir, "cores"));
        File.WriteAllText(Path.Combine(dir, "cores", "fceumm_libretro.dll"), "x");
        Assert.False(linux.GetRequirement("nes")!.Installed);                   // a Windows core is no use here

        File.WriteAllText(Path.Combine(dir, "cores", "fceumm_libretro.so"), "x");
        Assert.True(linux.GetRequirement("nes")!.Installed);
    }

    // ------------------------------------------------------------------ the install itself

    /// <summary>A small web server that serves one package file for the test.</summary>
    private sealed class PackageServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        public string Url { get; }

        public PackageServer(byte[] zip)
        {
            TcpListener probe = new(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = $"http://127.0.0.1:{port}/pkg.zip";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    HttpListenerContext ctx;
                    try { ctx = await _listener.GetContextAsync(); } catch { return; }
                    ctx.Response.ContentLength64 = zip.Length;
                    await ctx.Response.OutputStream.WriteAsync(zip);
                    ctx.Response.Close();
                }
            });
        }

        public void Dispose() => _listener.Close();
    }

    private static byte[] ZipOf(params (string path, string content)[] files)
    {
        using (MemoryStream ms = new())
        {
            using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                    foreach ((string? path, string? content) in files)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(path);
                        using (StreamWriter w = new(entry.Open()))
                        {
                            w.Write(content);
                        }
                    }
            }
            return ms.ToArray();
        }
    }

    [LinuxFact]
    public async Task Installing_on_linux_unpacks_the_appimage_into_the_install_folder_and_keeps_its_portable_home()
    {
        // A stand-in AppImage: a script that, like a real one, unpacks itself into squashfs-root when asked to.
        string Script = """
            #!/bin/sh
            if [ "$1" = "--appimage-extract" ]; then
              mkdir -p squashfs-root/usr/bin
              printf '#!/bin/sh\n' > squashfs-root/usr/bin/fake
              chmod +x squashfs-root/usr/bin/fake
              ln -s usr/bin/fake squashfs-root/AppRun
            fi
            """.Replace("\r\n", "\n") + "\n";   // Windows line endings would break the shebang ("#!/bin/sh\r")
        using (PackageServer server = new(ZipOf(("Fake-1/Fake.AppImage", Script), ("Fake-1/Fake.AppImage.home/.config/readme", "assets"))))
        {
            EmulatorDefinition fake = new()
            {
                Id = "fake", Name = "Fake", Source = new DirectUrl("http://unused.invalid/x.zip"), ExeName = "fake.exe", Platforms = ["nes"],
                Linux = new LinuxBuild(new DirectUrl(server.Url), "AppRun", AppImage: "Fake.AppImage"),
                BuildArguments = _ => "",
            };
            EmulatorManager manager = Manager(EmulatorHost.Linux);
            await manager.InstallAsync(new EmulatorRequirement(fake, "nes", null, false), null, default);

            string? exe = manager.FindExe(fake);
            Assert.NotNull(exe);
            string root = Path.GetDirectoryName(exe)!;
            Assert.Equal(manager.InstallDir(fake), root);                                          // the program sits at the top of the install folder
            Assert.False(File.Exists(Path.Combine(root, "Fake.AppImage")));                       // the image itself is gone once unpacked
            Assert.False(Directory.Exists(Path.Combine(root, "squashfs-root")));
            Assert.True(File.Exists(Path.Combine(root, "usr", "bin", "fake")));
            Assert.NotNull(EmulatorManager.PortableHome(root));                                    // the portable home came too
            Assert.True(File.Exists(Path.Combine(EmulatorManager.PortableHome(root)!, ".config", "readme")));
        }
    }

    // ------------------------------------------------------------------ starting it

    private LaunchContext Context(EmulatorHost host, string install)
    {
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, "game.nes"), InstallDir = install, ExePath = Path.Combine(install, "x"),
            PlatformSlug = "nes", CorePath = Path.Combine(install, "cores", "mesen_libretro.so"), RomId = 5, BiosFiles = [],
            Paths = _paths, Host = host,
        };
    }

    [Fact]
    public void On_linux_retroarch_is_pointed_at_our_own_config_and_its_portable_home()
    {
        EmulatorManager manager = Manager(EmulatorHost.Linux);
        EmulatorDefinition ra = EmulatorCatalog.RetroArch;
        LaunchContext ctx = Context(EmulatorHost.Linux, Path.Combine(_root, "ra"));
        string home = Path.Combine(ctx.InstallDir, "RetroArch-Linux-x86_64.AppImage.home");
        Directory.CreateDirectory(home);
        ProcessStartInfo psi = manager.BuildStartInfo(ra, ctx.ExePath, ctx);

        Assert.StartsWith("--config ", psi.Arguments);
        Assert.Contains("retroarch.cfg", psi.Arguments);
        Assert.Contains("--fullscreen", psi.Arguments);
        Assert.Contains("mesen_libretro.so", psi.Arguments);
        Assert.Equal(home, psi.Environment["HOME"]);                           // its own assets, and nothing written to the real home
        Assert.Equal("1", psi.Environment["SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS"]);   // pads are heard while the app is still in front
        Assert.Equal(ctx.InstallDir, psi.WorkingDirectory);
    }

    [Fact]
    public void On_windows_retroarch_is_started_as_before()
    {
        EmulatorManager manager = Manager(EmulatorHost.Windows);
        LaunchContext ctx = Context(EmulatorHost.Windows, Path.Combine(_root, "raw"));
        ProcessStartInfo psi = manager.BuildStartInfo(EmulatorCatalog.RetroArch, ctx.ExePath, ctx);

        Assert.DoesNotContain("--config", psi.Arguments);
        Assert.Equal(Environment.GetEnvironmentVariable("HOME"), psi.Environment.TryGetValue("HOME", out string? h) ? h : null);   // untouched
        Assert.StartsWith("-L ", psi.Arguments);
    }

    [Fact]
    public void The_windows_only_audio_and_controller_drivers_are_left_alone_on_linux()
    {
        string linuxDir = Path.Combine(_root, "cfg-linux");
        string windowsDir = Path.Combine(_root, "cfg-windows");
        EmulatorCatalog.RetroArch.Configure!(Context(EmulatorHost.Linux, linuxDir));
        EmulatorCatalog.RetroArch.Configure!(Context(EmulatorHost.Windows, windowsDir));

        string linux = File.ReadAllText(Path.Combine(linuxDir, "retroarch.cfg"));
        string windows = File.ReadAllText(Path.Combine(windowsDir, "retroarch.cfg"));

        Assert.DoesNotContain("audio_driver", linux);
        Assert.DoesNotContain("input_joypad_driver", linux);
        Assert.Contains("audio_driver = \"xaudio\"", windows);
        Assert.Contains("input_joypad_driver = \"sdl2\"", windows);
        // everything else is shared: fullscreen, our save folders, quit on Start+Select, resume where it stopped
        Assert.Contains("video_fullscreen = \"true\"", linux);
        Assert.Contains("savestate_auto_load = \"true\"", linux);
        Assert.Contains("input_quit_gamepad_combo = \"2\"", linux);
        Assert.Contains(Path.Combine(_root, "saves", "retroarch", "5"), linux);
    }

    [Fact]
    public void Closing_a_game_that_has_already_exited_does_not_throw()
    {
        using (Process p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            OperatingSystem.IsWindows() ? "cmd.exe" : "true", OperatingSystem.IsWindows() ? "/c exit" : "") { UseShellExecute = false })!)
        {
            p.WaitForExit();
            ProcessControl.RequestClose(p);
        }
    }

    [Fact]
    public void The_xenia_linux_package_format_unpacks_and_the_binary_is_found_inside_its_build_folder()
    {
        // a tar.xz laid out like the real package: build/bin/Linux/Release/xenia_canary plus a LICENSE at the top
        byte[] bytes = Convert.FromBase64String("/Td6WFoAAATm1rRGBMDOAYBQIQEWAAAAAAAAAMfueH3gJ/8Axl0AMR1JVmJ9t69PHZuwGHFsoFi2LAdwAC2u4ESh19hLuhkTc8Soc/4/SRj/CFuT729qBS/ZCzEaWP83UvDo18IlZmNSpu/stO89FJQNP2G8oiM1HbAI5Qx/XoMePDx0lvUQ39tBzjJe0pepfV2KIdOvRxf4RUnGfopa9nTgNkVHBkLyOrAekzMQWueW3jXU1MmEky3N2ZbA1a+Vs4/wMax+acyKfvFhxghUuYGujlZMd2aydhy4/YkcvPMxcUsT0eTRI6hCzckAAAAAdikbvcCVR3IAAeoBgFAAAAJdD8ixxGf7AgAAAAAEWVo=");
        string dir = Path.Combine(Path.GetTempPath(), "romm-xenia-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            string archive = Path.Combine(dir, "xenia_canary_linux.tar_.xz");
            File.WriteAllBytes(archive, bytes);
            RommFrontend.Core.Storage.CacheService.ExtractArchive(archive, Path.Combine(dir, "x"));
            Assert.True(File.Exists(Path.Combine(dir, "x", "build", "bin", "Linux", "Release", "xenia_canary")));
            Assert.True(File.Exists(Path.Combine(dir, "x", "LICENSE")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
