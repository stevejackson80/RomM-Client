using System.Runtime.InteropServices;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

public sealed class Rpcs3Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-rpcs3-" + Guid.NewGuid().ToString("N"));

    public Rpcs3Tests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private LaunchContext Context(string[]? bios = null, string? exe = null, EmulatorHost? host = null)
    {
        var install = Path.Combine(_root, "rpcs3");
        Directory.CreateDirectory(install);
        return new LaunchContext
        {
            RomPath = Path.Combine(_root, "game.iso"), InstallDir = install, ExePath = exe ?? Path.Combine(install, "rpcs3.exe"),
            PlatformSlug = "ps3", BiosFiles = bios ?? [], Paths = new AppPaths(_root), Host = host ?? EmulatorHost.Windows,
        };
    }

    // ------------------------------------------------------------------ YamlSettings

    [Fact]
    public void Yaml_settings_change_one_value_and_leave_everything_else_as_it_was()
    {
        var path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Core:\n  Preferred SPU Threads: 0\n  Debug: true\nMiscellaneous:\n  Exit RPCS3 when process finishes: false\n  Show trophy popups: true\nLog:\n  {}\n");

        var yaml = new YamlSettings(path);
        Assert.Equal("false", yaml.Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        yaml.Set("Miscellaneous", "Exit RPCS3 when process finishes", "true");
        yaml.Save();

        var lines = File.ReadAllLines(path);
        Assert.Equal(
            ["Core:", "  Preferred SPU Threads: 0", "  Debug: true", "Miscellaneous:", "  Exit RPCS3 when process finishes: true", "  Show trophy popups: true", "Log:", "  {}"],
            lines);
    }

    [Fact]
    public void Yaml_settings_add_a_missing_key_to_its_section_and_a_missing_section_at_the_end()
    {
        var path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Miscellaneous:\n  Show trophy popups: true\n\nLog:\n  {}\n");

        var yaml = new YamlSettings(path);
        yaml.Set("Miscellaneous", "Start games in fullscreen mode", "true");   // a new key: goes with its own section
        yaml.Set("Video", "Renderer", "Vulkan");                               // a new section
        yaml.Save();

        var text = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.Contains("Miscellaneous:\n  Show trophy popups: true\n  Start games in fullscreen mode: true\n", text);
        Assert.EndsWith("Video:\n  Renderer: Vulkan\n", text);
        Assert.Equal("Vulkan", new YamlSettings(path).Get("Video", "Renderer"));
    }

    [Fact]
    public void Yaml_settings_do_not_mistake_a_deeper_key_or_another_section_for_the_one_asked_about()
    {
        var path = Path.Combine(_root, "config.yml");
        File.WriteAllText(path, "Video:\n  Vulkan:\n    Renderer: nested\n  Renderer: Vulkan\nAudio:\n  Renderer: Cubeb\n");
        var yaml = new YamlSettings(path);
        Assert.Equal("Vulkan", yaml.Get("Video", "Renderer"));
        Assert.Equal("Cubeb", yaml.Get("Audio", "Renderer"));
        Assert.Null(yaml.Get("Video", "Missing"));
        Assert.Null(yaml.Get("Nope", "Renderer"));
    }

    [Fact]
    public void Yaml_settings_start_a_file_that_does_not_exist()
    {
        var path = Path.Combine(_root, "sub", "config.yml");
        var yaml = new YamlSettings(path);
        yaml.Set("Miscellaneous", "A", "1");
        yaml.Save();
        Assert.Equal("1", new YamlSettings(path).Get("Miscellaneous", "A"));
    }

    // ------------------------------------------------------------------ setup

    [Fact]
    public void Games_start_fullscreen_through_the_command_line_and_rpcs3_exits_when_the_game_ends()
    {
        var rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        Assert.Equal($"--no-gui --fullscreen \"{Path.Combine(_root, "game.iso")}\"", rpcs3.BuildArguments(Context()));

        var ctx = Context();
        rpcs3.Configure!(ctx);
        var yaml = new YamlSettings(Path.Combine(ctx.InstallDir, "config", "config.yml"));
        Assert.Equal("true", yaml.Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        Assert.Equal("true", yaml.Get("Miscellaneous", "Start games in fullscreen mode"));
    }

    [Fact]
    public void On_linux_the_settings_go_where_rpcs3_reads_them_which_is_not_where_windows_keeps_them()
    {
        var linux = Context(host: EmulatorHost.Linux);
        EmulatorCatalog.ById("rpcs3")!.Configure!(linux);
        Assert.Equal(Path.Combine(linux.InstallDir, "config.yml"), Rpcs3Setup.ConfigFile(linux));
        Assert.Equal("true", new YamlSettings(Path.Combine(linux.InstallDir, "config.yml")).Get("Miscellaneous", "Exit RPCS3 when process finishes"));
        Assert.False(File.Exists(Path.Combine(linux.InstallDir, "config", "config.yml")));
        Assert.EndsWith(Path.Combine("config", "config.yml"), Rpcs3Setup.ConfigFile(Context(host: EmulatorHost.Windows)));
    }

    [Fact]
    public void Rpcs3_is_available_on_linux_as_an_unpacked_appimage_that_keeps_its_data_in_the_install()
    {
        var rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        Assert.Equal("rpcs3", EmulatorCatalog.ForPlatform("ps3", null, EmulatorHost.Linux)?.Id);
        Assert.Equal("AppRun", rpcs3.ExeNameFor(EmulatorHost.Linux));
        Assert.Contains(rpcs3.Linux!.DataLinks!, l => l.Base == XdgBase.Config && l.Name == "rpcs3" && l.Target == "");
    }

    [Fact]
    public void Without_the_firmware_the_player_is_told_before_a_big_game_is_downloaded()
    {
        var rpcs3 = EmulatorCatalog.ById("rpcs3")!;
        var install = Context().InstallDir;

        Assert.Equal(Rpcs3Setup.FirmwareMissing, rpcs3.CheckFirmware!([], install));
        Assert.Null(rpcs3.CheckFirmware!([Path.Combine(_root, "PS3UPDAT.PUP")], install));   // the server has it: it can be installed
        Assert.Null(rpcs3.CheckFirmware!([Path.Combine(_root, "ps3updat.pup")], install));   // whatever the case of its name

        File.WriteAllText(Rpcs3Setup.FirmwareMarker(install), "");                            // already installed earlier
        Assert.Null(rpcs3.CheckFirmware!([], install));
    }

    [Fact]
    public void Firmware_that_rpcs3_has_unpacked_itself_counts_as_installed()
    {
        var install = Context().InstallDir;
        Assert.False(Rpcs3Setup.FirmwareInstalled(install));
        Directory.CreateDirectory(Path.Combine(install, "dev_flash", "sys"));
        Assert.False(Rpcs3Setup.FirmwareInstalled(install));   // an empty folder is not firmware
        File.WriteAllText(Path.Combine(install, "dev_flash", "sys", "internal.txt"), "x");
        Assert.True(Rpcs3Setup.FirmwareInstalled(install));
    }

    [Fact]
    public async Task Starting_a_game_without_any_firmware_stops_with_a_clear_message()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Rpcs3Setup.PrepareAsync(Context(), default));
        Assert.Equal(Rpcs3Setup.FirmwareMissing, ex.Message);
    }

    /// <summary>A stand-in for rpcs3 that records its arguments and exits with the given code.</summary>
    private string FakeRpcs3(int exitCode, string argsFile)
    {
        var path = Path.Combine(_root, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "fake-rpcs3.bat" : "fake-rpcs3.sh");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            File.WriteAllText(path, $"@echo off\r\necho %* > \"{argsFile}\"\r\nexit /b {exitCode}\r\n");
        else
        {
            File.WriteAllText(path, $"#!/bin/sh\necho \"$@\" > '{argsFile}'\nexit {exitCode}\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return path;
    }

    [Fact]
    public async Task The_firmware_is_installed_once_through_rpcs3_and_remembered()
    {
        var argsFile = Path.Combine(_root, "args.txt");
        var pup = Path.Combine(_root, "PS3UPDAT.PUP");
        File.WriteAllText(pup, "fake");
        var ctx = Context([pup], FakeRpcs3(0, argsFile));

        await Rpcs3Setup.PrepareAsync(ctx, default);

        Assert.Contains("--installfw", File.ReadAllText(argsFile));
        Assert.Contains("PS3UPDAT.PUP", File.ReadAllText(argsFile));
        Assert.True(File.Exists(Rpcs3Setup.FirmwareMarker(ctx.InstallDir)));

        File.Delete(argsFile);
        await Rpcs3Setup.PrepareAsync(ctx, default);   // the second time nothing is run
        Assert.False(File.Exists(argsFile));
    }

    [Fact]
    public async Task A_firmware_file_rpcs3_rejects_is_reported_not_ignored()
    {
        var pup = Path.Combine(_root, "PS3UPDAT.PUP");
        File.WriteAllText(pup, "not really firmware");
        var ctx = Context([pup], FakeRpcs3(3, Path.Combine(_root, "args.txt")));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Rpcs3Setup.PrepareAsync(ctx, default));
        Assert.Contains("could not install", ex.Message);
        Assert.Contains("exit code 3", ex.Message);
        Assert.False(File.Exists(Rpcs3Setup.FirmwareMarker(ctx.InstallDir)));   // so it is tried again next time
    }
}
