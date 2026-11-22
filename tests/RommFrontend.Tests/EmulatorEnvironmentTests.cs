using System.Diagnostics;
using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

namespace RommFrontend.Tests;

/// <summary>Tests for emulator environment.</summary>
public sealed class EmulatorEnvironmentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "romm-env-" + Guid.NewGuid().ToString("N"));

    public EmulatorEnvironmentTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void Azahar_is_started_without_directinput_so_it_does_not_hang_on_game_devices()
    {
        EmulatorDefinition azahar = EmulatorCatalog.ById("azahar")!;
        Assert.Equal("0", azahar.Environment!["SDL_DIRECTINPUT_ENABLED"]);
    }

    [WindowsFact]
    public async Task An_emulators_environment_variables_reach_its_process()
    {
        AppPaths paths = new(_root);
        paths.EnsureCreated();
        EmulatorDefinition fake = new()
        {
            Id = "envtest", Name = "Env test", Source = new DirectUrl("https://example.invalid/x.zip"), ExeName = "cmd.exe", Platforms = ["x"],
            Environment = new Dictionary<string, string> { ["ROMM_TEST_VAR"] = "hello-from-the-frontend" },
            BuildArguments = _ => "/c echo %ROMM_TEST_VAR%> out.txt",
        };
        EmulatorManager manager = new(paths, new AppSettings());
        Directory.CreateDirectory(manager.InstallDir(fake));
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(manager.InstallDir(fake), "cmd.exe"));

        using (Process proc = await manager.LaunchAsync(new EmulatorRequirement(fake, "x", null, true), "game.rom", [], default))
        {
            await proc.WaitForExitAsync();

            Assert.Equal("hello-from-the-frontend", File.ReadAllText(Path.Combine(manager.InstallDir(fake), "out.txt")).Trim());
        }
    }
}
