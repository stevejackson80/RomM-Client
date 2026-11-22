using RommFrontend.Core.Emulators;
using RommFrontend.Core.Storage;

string platform = args.Length > 0 ? args[0] : "nes";
string rom = args.Length > 1 ? args[1] : throw new ArgumentException("Usage: LinuxPlaySmoke <platform> <rom file> [seconds]");
int seconds = args.Length > 2 ? int.Parse(args[2]) : 12;

// SMOKE_ROOT moves the data folder (RPCS3, for one, refuses to run from a temporary location).
string root = Environment.GetEnvironmentVariable("SMOKE_ROOT") is { Length: > 0 } custom ? custom : Path.Combine(Path.GetTempPath(), "romm-playsmoke");
AppPaths paths = new AppPaths(root);
paths.EnsureCreated();
AppSettings settings = new AppSettings();
if (Environment.GetEnvironmentVariable("SMOKE_EXTRA_ARGS") is { Length: > 0 } extra) settings.ExtraArgs[platform == "nes" ? "retroarch" : platform] = extra;
// SMOKE_POINTER=Motion (or MotionReversed) chooses the Wii pointer mode for the game the tool launches (its RomM id is 1).
if (Enum.TryParse<WiiPointerMode>(Environment.GetEnvironmentVariable("SMOKE_POINTER"), true, out WiiPointerMode pointer)) settings.SetWiiPointer(1, pointer);
EmulatorManager manager = new EmulatorManager(paths, settings);
Console.WriteLine($"host: {manager.Host.Name}");

EmulatorRequirement req = manager.GetRequirement(platform) ?? throw new InvalidOperationException($"No emulator for {platform} on {manager.Host.Name}.");
Console.WriteLine($"emulator: {req.Emulator.Name}, core: {req.Core}, installed: {req.Installed}");
if (!req.Installed)
{
    string last = "";
    Progress<(string stage, double fraction)> progress = new Progress<(string stage, double fraction)>(p =>
    {
        string line = $"  {p.stage}";
        if (line != last) { Console.WriteLine(line); last = line; }
    });
    await manager.InstallAsync(req, progress, default);
    req = manager.GetRequirement(platform)!;
    Console.WriteLine($"installed now: {req.Installed}");
}

// SMOKE_PAD="name|Xbox" (or PlayStation, Other) pretends that controller is connected.
GamepadInfo? pad = null;
if (Environment.GetEnvironmentVariable("SMOKE_PAD") is { Length: > 0 } padSpec)
{
    string[] parts = padSpec.Split('|');
    pad = new GamepadInfo(parts[0], parts.Length > 1 && Enum.TryParse<GamepadFamily>(parts[1], out GamepadFamily family) ? family : GamepadFamily.Other);
}
// SMOKE_BIOS="file;file" gives the emulator its firmware files, as the app does from the server.
string[] bios = (Environment.GetEnvironmentVariable("SMOKE_BIOS") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
// Like the app: unpack or otherwise prepare the game file first, and show what would be synced.
await manager.PrepareRomAsync(req, rom, bios, new Progress<(string stage, double fraction)>(p => Console.WriteLine($"  {p.stage}")), default, romId: 1);
foreach (RommFrontend.Core.Saves.SaveItem item in manager.SaveItemsFor(req, rom, romId: 1)) Console.WriteLine($"save item: {item.Slot} {(item.IsFolder ? "folder" : "file")} {item.LocalPath}");
using (System.Diagnostics.Process process = await manager.LaunchAsync(req, rom, bios, default, romId: 1, gamepad: pad))
{
    Console.WriteLine($"arguments: {process.StartInfo.Arguments}");
    Console.WriteLine($"started pid {process.Id}");
    await Task.Delay(TimeSpan.FromSeconds(seconds));
    Console.WriteLine($"after {seconds}s: running = {!process.HasExited}");
    if (process.HasExited) { Console.WriteLine($"exit code {process.ExitCode}"); return 1; }

    ProcessControl.RequestClose(process);
    bool closed = process.WaitForExit(TimeSpan.FromSeconds(6));
    Console.WriteLine($"asked it to close: exited = {closed}" + (closed ? $", exit code {process.ExitCode}" : ""));
    int leftover = System.Diagnostics.Process.GetProcesses().Count(p => { try { return p.ProcessName.Contains("retroarch", StringComparison.OrdinalIgnoreCase); } catch { return false; } });
    Console.WriteLine($"retroarch processes still running: {leftover}");
    if (!closed) process.Kill(entireProcessTree: true);
    return closed ? 0 : 2;
}
