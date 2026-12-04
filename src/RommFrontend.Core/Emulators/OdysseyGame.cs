using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Magnavox Odyssey games, played with Odyemu (Paul Robson and David Winter, 1999), a DOS program, inside the DOSBox Pure core. No libretro
/// core plays the Odyssey. A game is a ".MO1" cartridge file (a few lines of text saying which pins are joined) and, for some games, a ".BO1"
/// overlay it names on an "@" line. Odyemu comes with no licence, so it is not shipped: it is downloaded from its home on first use, checked
/// against a fixed checksum, and only its program files are kept (its zip also holds the cartridges and an overlay, which come from RomM instead).
/// Each start builds a folder DOSBox Pure opens as drive C: Odyemu, the cartridge, its overlays, a DOSBOX.BAT that DOSBox Pure runs by itself,
/// and a DOS.YML that maps the pad to Odyemu's keys. Tried by hand: Tennis starts with its court; without its overlay Odyemu stops with
/// "Runtime error 002" (file not found), so a missing overlay is reported before starting.
/// </summary>
public static partial class OdysseyGame
{
    /// <summary>The platform's slug.</summary>
    public const string Platform = "odyssey";

    /// <summary>The core Odyemu runs in.</summary>
    public const string Core = "dosbox_pure_libretro";

    /// <summary>Odyemu's download, from the Pong-Story site that hosts it (linked from the emulator's own readme).</summary>
    public const string OdyemuUrl = "https://www.pong-story.com/zip/odyemu.zip";

    /// <summary>The SHA-256 of the one release there is (1999), as downloaded in December 2026: a zip of any other content is refused.</summary>
    public const string OdyemuSha256 = "e47181d8883c9ade693ed7b8d4392f938b6442750051733d057756716c701e07";

    /// <summary>The program's own files in the zip (under its "Odyemu" folder). KEYBOARD.DAT holds the default keys the pad mapping below uses.</summary>
    internal static readonly string[] ProgramFiles = ["ODYEMU.EXE", "ODYEMU.INI", "KEYBOARD.DAT"];

    /// <summary>What the cartridge is called inside DOS, so a server name that is not a DOS 8.3 name ("Tennis (World).mo1") still runs.</summary>
    internal const string CartridgeName = "GAME.MO1";

    private const long MaxDownloadBytes = 1024 * 1024;   // the zip is 32 KB; anything far bigger is not it

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        HttpClient h = new() { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
        return h;
    }

    /// <summary>
    /// The pad, as DOSBox Pure's "content provided mapping" (dosbox_pure_pad.h, ParseInputYML; key names from DBP_YMLKeyCommands), mapped to
    /// Odyemu's player 1 keys from its readme: Q/W left and right, R/D up and down, T/F English up and down, Z serve. DOSBox Pure applies
    /// this to the first pad only, so player 2 uses Odyemu's keyboard keys (Y/U, O/K, P/L, M).
    /// </summary>
    internal const string PadMapping =
        "input_pad_left: q\r\ninput_pad_right: w\r\ninput_pad_up: r\r\ninput_pad_down: d\r\n" +
        "input_pad_lstick_left: q\r\ninput_pad_lstick_right: w\r\ninput_pad_lstick_up: r\r\ninput_pad_lstick_down: d\r\n" +
        "input_pad_l: t\r\ninput_pad_r: f\r\ninput_pad_b: z\r\n";

    /// <summary>True when this launch is an Odyssey game in DOSBox Pure.</summary>
    public static bool Applies(LaunchContext ctx) =>
        PlatformCatalog.Canonical(ctx.PlatformSlug) == Platform && ctx.CorePath is { } core
        && Path.GetFileNameWithoutExtension(core).Equals(Core, StringComparison.OrdinalIgnoreCase);

    /// <summary>Where Odyemu's program files are kept, in RetroArch's folder.</summary>
    internal static string OdyemuDir(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "odyemu");

    /// <summary>The folder DOSBox Pure is started with: named after the game, so RetroArch's saves and states are named after it as well.</summary>
    public static string RunFolder(LaunchContext ctx)
    {
        // The folder is deleted and made again at each start, so its name must never be empty or "..", which would point at a folder above it.
        string name = Storage.AppPaths.Safe(Path.GetFileNameWithoutExtension(ctx.RomPath)).Trim().Trim('.');
        return Path.Combine(OdyemuDir(ctx), "run", name.Length == 0 ? "game" : name);
    }

    /// <summary>
    /// The game's cartridge file: the game file itself, or, for a game RomM keeps as a folder (the cartridge and its overlay, which arrive with a
    /// playlist RomM adds), the ".MO1" beside it, the one named like the game first. Null when there is none.
    /// </summary>
    public static string? FindCartridge(string romPath)
    {
        if (IsCartridge(romPath) && File.Exists(romPath)) return romPath;
        string? folder = Directory.Exists(romPath) ? romPath : Path.GetDirectoryName(romPath);
        if (folder is null || !Directory.Exists(folder)) return null;
        List<string> found = Directory.EnumerateFiles(folder).Where(IsCartridge).Order(StringComparer.OrdinalIgnoreCase).ToList();
        string name = Path.GetFileNameWithoutExtension(romPath);
        return found.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase)) ?? found.FirstOrDefault();
    }

    private static bool IsCartridge(string path) => Path.GetExtension(path).Equals(".mo1", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The overlays a cartridge names ("@TENNIS.BO1"). Odyemu reads them from its own folder, so only a plain DOS file name is accepted: anything with a
    /// folder in it, or too long for DOS, is returned as it is and later reported as not found.
    /// </summary>
    internal static IReadOnlyList<string> Overlays(string cartridge) =>
        File.ReadLines(cartridge).Select(l => l.Trim()).Where(l => l.StartsWith('@')).Select(l => l[1..].Trim()).Where(n => n.Length > 0).ToList();

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,8}\.[A-Za-z0-9]{1,3}$")]
    private static partial Regex DosFileName();

    /// <summary>The file beside the cartridge with this name, in any capitals (Linux tells them apart); null when it isn't there or isn't a plain DOS name.</summary>
    internal static string? Beside(string cartridge, string name)
    {
        if (!DosFileName().IsMatch(name)) return null;
        string folder = Path.GetDirectoryName(cartridge)!;
        return Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Gets Odyemu (once) and builds the folder the game starts from. Throws a message for the player when something the game needs is missing.</summary>
    public static async Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string cartridge = FindCartridge(ctx.RomPath)
            ?? throw new InvalidDataException($"{Path.GetFileName(ctx.RomPath)} has no .MO1 cartridge file with it. Check the game's files in RomM.");
        foreach (string overlay in Overlays(cartridge))
            if (Beside(cartridge, overlay) is null)
                throw new InvalidDataException($"{Path.GetFileName(cartridge)} needs the overlay {overlay}, which isn't with the game. Add it to the game's folder in RomM.");
        if (!HasOdyemu(OdyemuDir(ctx)))
        {
            progress?.Report(("Downloading Odyemu", double.NaN));
            await DownloadOdyemuAsync(Http, OdyemuDir(ctx), ct);
        }
        BuildRunFolder(OdyemuDir(ctx), cartridge, RunFolder(ctx));
    }

    internal static bool HasOdyemu(string dir) => ProgramFiles.All(f => File.Exists(Path.Combine(dir, f)));

    /// <summary>Downloads Odyemu's zip, refuses it unless its checksum is the known one, and keeps only the program files.</summary>
    internal static async Task DownloadOdyemuAsync(HttpClient http, string dir, CancellationToken ct)
    {
        byte[] zip;
        try
        {
            using (HttpResponseMessage resp = await http.GetAsync(OdyemuUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength is > MaxDownloadBytes) throw new InvalidDataException(NotOdyemu);
                using (MemoryStream buffer = new())
                {
                    using (Stream body = await resp.Content.ReadAsStreamAsync(ct))
                    {
                        byte[] chunk = new byte[16384];
                        int read;
                        while ((read = await body.ReadAsync(chunk, ct)) > 0)
                        {
                            buffer.Write(chunk, 0, read);
                            if (buffer.Length > MaxDownloadBytes) throw new InvalidDataException(NotOdyemu);
                        }
                    }
                    zip = buffer.ToArray();
                }
            }
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Odyemu, which plays Odyssey games, didn't download from pong-story.com. Check the internet connection and try again.");
        }
        InstallOdyemu(zip, dir);
    }

    private const string NotOdyemu = "The Odyemu download from pong-story.com isn't the file the app expects, so it wasn't used. Odyssey games can't start until it is.";

    /// <summary>Checks the zip's checksum, then writes the program files (and only those, by name) into <paramref name="dir"/>.</summary>
    internal static void InstallOdyemu(byte[] zip, string dir)
    {
        if (!Convert.ToHexString(SHA256.HashData(zip)).Equals(OdyemuSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(NotOdyemu);
        Directory.CreateDirectory(dir);
        using (MemoryStream stream = new(zip))
        {
            using (ZipArchive archive = new(stream, ZipArchiveMode.Read))
            {
                foreach (string name in ProgramFiles)
                {
                    ZipArchiveEntry entry = archive.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidDataException(NotOdyemu);
                    string target = Path.Combine(dir, name);
                    using (Stream from = entry.Open())
                    {
                        using (FileStream to = File.Create(target + ".part"))
                        {
                            from.CopyTo(to);
                        }
                    }
                    File.Move(target + ".part", target, overwrite: true);
                }
            }
        }
    }

    /// <summary>
    /// Makes the folder DOSBox Pure opens as C:, afresh: Odyemu's program files, the cartridge as <see cref="CartridgeName"/>, the overlays it
    /// names (under those names), DOSBOX.BAT, which DOSBox Pure runs at start when it is at the root of C: (dosbox_pure_libretro.cpp), and DOS.YML.
    /// </summary>
    internal static void BuildRunFolder(string odyemuDir, string cartridge, string runFolder)
    {
        if (Directory.Exists(runFolder)) Directory.Delete(runFolder, true);
        Directory.CreateDirectory(runFolder);
        foreach (string name in ProgramFiles) File.Copy(Path.Combine(odyemuDir, name), Path.Combine(runFolder, name));
        File.Copy(cartridge, Path.Combine(runFolder, CartridgeName));
        foreach (string overlay in Overlays(cartridge))
            if (Beside(cartridge, overlay) is { } file)
                File.Copy(file, Path.Combine(runFolder, overlay.ToUpperInvariant()), overwrite: true);
        File.WriteAllText(Path.Combine(runFolder, "DOSBOX.BAT"), $"ODYEMU {CartridgeName}\r\n", Encoding.ASCII);
        File.WriteAllText(Path.Combine(runFolder, "DOS.YML"), PadMapping, Encoding.ASCII);
    }
}
