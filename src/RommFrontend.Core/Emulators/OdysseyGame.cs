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
/// Each start builds a folder with Odyemu, the cartridge, its overlays, a batch file that starts Odyemu (DOSBox Pure is given that file, runs it,
/// and opens its folder as C:) and a DOS.YML that maps the pad to Odyemu's keys. Tried by hand: Tennis starts with its court; without its overlay Odyemu stops with
/// "Runtime error 002" (file not found), so a missing overlay is reported before starting.
/// </summary>
public static partial class OdysseyGame
{
    /// <summary>The platform's slug.</summary>
    public const string Platform = "odyssey";

    /// <summary>The core Odyemu runs in: the platform's core in <see cref="PlatformCatalog"/>.</summary>
    public static string Core => PlatformCatalog.DefaultCore(Platform)!;

    /// <summary>Odyemu's download, from the Pong-Story site that hosts it (linked from the emulator's own readme).</summary>
    public const string OdyemuUrl = "https://www.pong-story.com/zip/odyemu.zip";

    /// <summary>The SHA-256 of the zip as served in December 2026 (Odyemu dates from 1999; some cartridge files in it are dated 2011): any other content is refused.</summary>
    public const string OdyemuSha256 = "e47181d8883c9ade693ed7b8d4392f938b6442750051733d057756716c701e07";

    /// <summary>The program's own files in the zip (under its "Odyemu" folder). KEYBOARD.DAT holds the default keys the pad mapping below uses.</summary>
    internal static readonly string[] ProgramFiles = ["ODYEMU.EXE", "ODYEMU.INI", "KEYBOARD.DAT"];

    /// <summary>What the cartridge is called inside DOS, so a server name that is not a DOS 8.3 name ("Tennis (World).mo1") still runs.</summary>
    internal const string CartridgeName = "GAME.MO1";

    /// <summary>The largest cartridge read: a real .MO1 is a few short lines (Tennis is 60 bytes), so anything near this is not one.</summary>
    internal const long MaxCartridgeBytes = 64 * 1024;

    private const long MaxDownloadBytes = 1024 * 1024;   // the zip is 32 KB; anything far bigger is not it

    /// <summary>How long the whole download may take, body included (HttpClient's own timeout stops at the headers when the body is streamed).</summary>
    private static readonly TimeSpan DownloadTimeLimit = TimeSpan.FromSeconds(60);

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        HttpClient h = new() { Timeout = DownloadTimeLimit };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("RommFrontend/1.0");
        return h;
    }

    /// <summary>
    /// The pad, as DOSBox Pure's "content provided mapping" (dosbox_pure_pad.h, ParseInputYML; key names from DBP_YMLKeyCommands), mapped to
    /// Odyemu's player 1 keys from its readme and KEYBOARD.DAT: Q/W left and right, R/D up and down, T/F English up and down, Z serve. DOSBox Pure applies
    /// this to the first pad only, so player 2 uses Odyemu's keyboard keys: Y/U, O/K, P/L and N (KEYBOARD.DAT holds scan code 0x31, N; the readme says M).
    /// </summary>
    internal const string PadMapping =
        "input_pad_left: q\r\ninput_pad_right: w\r\ninput_pad_up: r\r\ninput_pad_down: d\r\n" +
        "input_pad_lstick_left: q\r\ninput_pad_lstick_right: w\r\ninput_pad_lstick_up: r\r\ninput_pad_lstick_down: d\r\n" +
        "input_pad_l: t\r\ninput_pad_r: f\r\ninput_pad_b: z\r\n";

    /// <summary>True when this launch is an Odyssey game in DOSBox Pure.</summary>
    public static bool Applies(LaunchContext ctx) =>
        PlatformCatalog.Canonical(ctx.PlatformSlug) == Platform && ctx.CorePath is { } path
        // The catalog's name first: the core's path is a short 8.3 name under a folder with an accented letter (AsciiLaunchPath).
        && (ctx.CoreName ?? Path.GetFileNameWithoutExtension(path)).Equals(Core, StringComparison.OrdinalIgnoreCase);

    /// <summary>Where Odyemu's program files are kept, in RetroArch's folder.</summary>
    internal static string OdyemuDir(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "odyemu");

    /// <summary>The folder made for the game at each start, one per RomM game.</summary>
    public static string RunFolder(LaunchContext ctx) =>
        Path.Combine(OdyemuDir(ctx), "run", ctx.RomId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// What RetroArch saves and states are named after: the batch file DOSBox Pure is started with. A file is given rather than the folder because
    /// RetroArch names a folder's saves by cutting the whole path at its last dot (runloop.c, runloop_content_basename), which on Linux falls in
    /// ".local" and leaves no name at all; DOSBox Pure opens a batch file's folder as C: and runs it (tried: Tennis starts, saves are ODYSSEY.*).
    /// </summary>
    public const string SaveName = "ODYSSEY";

    /// <summary>The batch file RetroArch is given; it starts Odyemu with the cartridge.</summary>
    public static string StartFile(LaunchContext ctx) => Path.Combine(RunFolder(ctx), SaveName + ".BAT");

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
    /// The overlays a cartridge names ("@TENNIS.BO1"). Odyemu reads them from its own folder, so only a plain DOS name ending ".BO1" is accepted:
    /// anything else is returned as it is and later reported as not found.
    /// </summary>
    internal static IReadOnlyList<string> Overlays(string cartridge) =>
        File.ReadLines(cartridge).Select(l => l.Trim()).Where(l => l.StartsWith('@')).Select(l => l[1..].Trim()).Where(n => n.Length > 0).ToList();

    /// <summary>
    /// An overlay's name: up to eight plain letters, then ".BO1", the only overlay type in Odyemu's notes (ODYEMU.TXT, "RLE Compressed BMP").
    /// Nothing else is copied, so a cartridge can't replace Odyemu or the start files, or add a file DOSBox Pure acts on (C:\AUTOBOOT.DBP).
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,8}\.[Bb][Oo]1$")]
    private static partial Regex OverlayName();

    /// <summary>The overlay beside the cartridge with this name, in any capitals (Linux tells them apart); null when it isn't there or isn't an overlay's name.</summary>
    internal static string? Beside(string cartridge, string name)
    {
        if (!OverlayName().IsMatch(name)) return null;
        string folder = Path.GetDirectoryName(cartridge)!;
        return Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Gets Odyemu (once) and builds the folder the game starts from. Throws a message for the player when something the game needs is missing.</summary>
    public static async Task PrepareAsync(LaunchContext ctx, IProgress<(string stage, double fraction)>? progress, CancellationToken ct)
    {
        string? found = FindCartridge(ctx.RomPath);
        if (found is null)
        {
            // The cache keeps a zipped game zipped (RetroArch cores read zips), but Odyemu needs the files themselves.
            if (Path.GetExtension(ctx.RomPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"{Path.GetFileName(ctx.RomPath)} is zipped. Store the game's .MO1 file, and its .BO1 overlay if it has one, unzipped in its folder in RomM.");
            throw new InvalidDataException($"{Path.GetFileName(ctx.RomPath)} has no .MO1 cartridge file with it. Check the game's files in RomM.");
        }
        string cartridge = found;
        if (new FileInfo(cartridge).Length > MaxCartridgeBytes)
            throw new InvalidDataException($"{Path.GetFileName(cartridge)} is too big to be an Odyssey cartridge. Check the game's files in RomM.");
        IReadOnlyList<string> overlays;
        try { overlays = Overlays(cartridge); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"{cartridge} couldn't be read. Check the file isn't open in another program, then try again.");
        }
        foreach (string overlay in overlays)
        {
            if (Beside(cartridge, overlay) is null)
                throw new InvalidDataException($"{Path.GetFileName(cartridge)} needs the overlay {overlay}, which isn't with the game. Add it to the game's folder in RomM.");
        }
        if (!HasOdyemu(OdyemuDir(ctx)))
        {
            progress?.Report(("Downloading Odyemu", double.NaN));
            await DownloadOdyemuAsync(Http, OdyemuDir(ctx), ct);
        }
        BuildRunFolder(OdyemuDir(ctx), cartridge, RunFolder(ctx));
        ApplyCoreOptions(OptionsFile(ctx));
    }

    /// <summary>
    /// DOSBox Pure's options for Odyssey games only. RetroArch reads "config/&lt;core's library name&gt;/&lt;game's name&gt;.opt" in place of the
    /// core's shared options when it exists (runloop.c, runloop_init_core_options_path, with game_specific_options on, as it is by default).
    /// DOSBox Pure's library name is "DOSBox-pure" (dosbox_pure_libretro.cpp, retro_get_system_info), and every Odyssey game is started as ODYSSEY.
    /// The folder is RetroArch's own "config" in its install folder, as on Windows (tried there; the Amstrad CPC's options rely on the same); on Linux
    /// RetroArch may look in its home config folder instead, which is untried. If it does, the core's default start menu still starts the game.
    /// </summary>
    public static string OptionsFile(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "config", "DOSBox-pure", SaveName + ".opt");

    /// <summary>
    /// Keeps DOSBox Pure's start menu at its default for Odyssey games, whatever a DOS player chose: "99" starts ODYSSEY.BAT by itself and
    /// shows the menu again if Odyemu quits; with "-1" ("always show menu") the game would not start by itself. The values that close RetroArch
    /// when the game ends ("0", "3", "5") are untried here, and a pad player has no key to quit Odyemu anyway (it is left from RetroArch's menu).
    /// Values are from DOSBox Pure's option list (core_options.h). The pad mapping needs no
    /// option: DOS.YML's pad keys are used whatever "dosbox_pure_auto_mapping" says (dosbox_pure_pad.h sets them as the mapping itself; that
    /// option only turns the core's own game list on or off). Every other DOSBox Pure option is at the core's default for Odyssey games, as
    /// RetroArch reads only this file, and anything the player changes in RetroArch's menu during one is kept here.
    /// </summary>
    internal static void ApplyCoreOptions(string file)
    {
        try
        {
            FlatCfg cfg = new(file);
            cfg.Set("dosbox_pure_menu_time", "99");
            cfg.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"The Odyssey's DOSBox Pure settings couldn't be saved in {file}. Check the folder can be written to, then try again.");
        }
    }

    /// <summary>Whether Odyemu's program files are all in this folder, so it isn't downloaded again.</summary>
    internal static bool HasOdyemu(string dir) => ProgramFiles.All(f => File.Exists(Path.Combine(dir, f)));

    /// <summary>Downloads Odyemu's zip, refuses it unless its checksum is the known one, and keeps only the program files.</summary>
    internal static async Task DownloadOdyemuAsync(HttpClient http, string dir, CancellationToken ct)
    {
        byte[] zip;
        try
        {
            using (CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(DownloadTimeLimit);
                zip = await ReadZipAsync(http, limit.Token);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is IOException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))   // a timeout, not the player cancelling
        {
            throw new InvalidOperationException("Odyemu, which plays Odyssey games, didn't download from pong-story.com. Check the internet connection and try again.");
        }
        InstallOdyemu(zip, dir);
    }

    /// <summary>The zip's bytes, refused as soon as it is far bigger than Odyemu.</summary>
    private static async Task<byte[]> ReadZipAsync(HttpClient http, CancellationToken ct)
    {
        using (HttpResponseMessage resp = await http.GetAsync(OdyemuUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            // The site answered without the file (moved or gone): the app needs updating, which the internet connection won't fix.
            if (!resp.IsSuccessStatusCode)
                throw new InvalidDataException($"pong-story.com didn't send Odyemu (it answered {(int)resp.StatusCode}), so Odyssey games can't start. Send a report from Report a problem on the main menu so the app can be updated.");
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
                return buffer.ToArray();
            }
        }
    }

    private const string NotOdyemu = "The Odyemu download from pong-story.com isn't the file the app expects, so it wasn't used and Odyssey games can't start. Send a report from Report a problem on the main menu so the app can be updated.";

    /// <summary>Checks the zip's checksum, then writes the program files (and only those, by name) into <paramref name="dir"/>.</summary>
    internal static void InstallOdyemu(byte[] zip, string dir)
    {
        if (!Convert.ToHexString(SHA256.HashData(zip)).Equals(OdyemuSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(NotOdyemu);
        try
        {
            WriteProgramFiles(zip, dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Odyemu couldn't be saved in {dir}. Check there's free space and the folder can be written to, then try again.");
        }
    }

    /// <summary>Writes the program files, and only those, by name.</summary>
    private static void WriteProgramFiles(byte[] zip, string dir)
    {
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
    /// names (under those names), the batch file that starts Odyemu (see <see cref="SaveName"/>) and DOS.YML, read from the root of C:.
    /// </summary>
    internal static void BuildRunFolder(string odyemuDir, string cartridge, string runFolder)
    {
        try { if (Directory.Exists(runFolder)) Directory.Delete(runFolder, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A RetroArch still open from an earlier game holds the files.
            throw new InvalidOperationException("The last Odyssey game is still open in RetroArch. Close RetroArch and try again.");
        }
        try
        {
            Directory.CreateDirectory(runFolder);
            foreach (string name in ProgramFiles) File.Copy(Path.Combine(odyemuDir, name), Path.Combine(runFolder, name));
            File.Copy(cartridge, Path.Combine(runFolder, CartridgeName));
            foreach (string overlay in Overlays(cartridge))
                if (Beside(cartridge, overlay) is { } file)
                    File.Copy(file, Path.Combine(runFolder, overlay.ToUpperInvariant()), overwrite: true);
            File.WriteAllText(Path.Combine(runFolder, SaveName + ".BAT"), $"@ODYEMU {CartridgeName}\r\n", Encoding.ASCII);
            File.WriteAllText(Path.Combine(runFolder, "DOS.YML"), PadMapping, Encoding.ASCII);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"The Odyssey game couldn't be set up in {runFolder}. Check there's free space and the folder can be written to, then try again.");
        }
    }
}
