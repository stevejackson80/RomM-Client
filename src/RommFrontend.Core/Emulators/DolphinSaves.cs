using System.Text;
using RommFrontend.Core.Saves;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Where Dolphin keeps a game's save data, for syncing it with the server.
/// A Wii game's save is a folder named after the game's ID (<c>User/Wii/title/00010000/&lt;ID as hex&gt;</c>), so it is found
/// by reading the ID from the disc and synced in place. GameCube games all share one memory card by default, which can't be
/// split per game, so each game is given a memory card file of its own (like DuckStation and PCSX2 here) and that file is synced.
/// </summary>
public static class DolphinSaves
{
    /// <summary>Wii saves belong to this "title type": it is what discs (as opposed to channels) use.</summary>
    private const string WiiDiscTitleType = "00010000";

    /// <summary>The 4-letter game ID (for example "RMGE") of a disc image, or null when it can't be read.</summary>
    public static string? GameId(string path)
    {
        try
        {
            using (FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[]? magic = ReadAt(file, 0, 4);
                if (magic is null) return null;

                // Where the 128-byte disc header (starting with the 6-letter game ID) sits depends on the file format.
                long offset = Encoding.ASCII.GetString(magic) switch
                {
                    "WBFS" => 0x200L,        // WBFS keeps a copy of the disc header after its own
                    "WIA\u0001" or "RVZ\u0001" => 0x58L,   // WIA / RVZ: stored uncompressed in the file header
                    "CISO" => 0x8000L,       // CISO: the disc follows a 32 KB header
                    _ => IsGcz(magic) ? -1L : 0L,   // a plain disc image (ISO, GCM) starts with it; GCZ is compressed, so can't be read cheaply
                };
                if (offset < 0) return null;

                byte[]? id = ReadAt(file, offset, 4);
                if (id is null || !id.All(b => b is >= 0x30 and <= 0x7A)) return null;   // letters and digits only, or this isn't a disc
                return Encoding.ASCII.GetString(id);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsGcz(byte[] magic) => magic[0] == 0x01 && magic[1] == 0xC0 && magic[2] == 0x0B && magic[3] == 0xB1;

    private static byte[]? ReadAt(FileStream file, long offset, int count)
    {
        if (file.Length < offset + count) return null;
        file.Seek(offset, SeekOrigin.Begin);
        byte[] buffer = new byte[count];
        return file.Read(buffer, 0, count) == count ? buffer : null;
    }

    /// <summary>The ID as Dolphin writes it in a folder name: the four letters' codes in hex, lower case.</summary>
    public static string TitleFolderName(string gameId) => Convert.ToHexString(Encoding.ASCII.GetBytes(gameId)).ToLowerInvariant();

    private static bool IsWii(LaunchContext ctx) => PlatformCatalog.Canonical(ctx.PlatformSlug) == "wii";

    /// <summary>This Wii game's whole save folder, or null when the game's ID can't be read.</summary>
    public static string? WiiSaveFolder(LaunchContext ctx) =>
        GameId(ctx.RomPath) is { } id
            ? Path.Combine(ctx.InstallDir, "User", "Wii", "title", WiiDiscTitleType, TitleFolderName(id))
            : null;

    /// <summary>The name this game's memory card is configured with. Dolphin does not use it as it is (see <see cref="GameCubeCard"/>).</summary>
    private static string CardBaseName(LaunchContext ctx) =>
        $"romm-{(ctx.RomId > 0 ? ctx.RomId.ToString() : EmulatorSaves.SafeFileName(Path.GetFileNameWithoutExtension(ctx.RomPath)))}";

    private static string GcFolder(LaunchContext ctx) => Path.Combine(ctx.InstallDir, "User", "GC");

    /// <summary>The memory card path handed to Dolphin.</summary>
    private static string ConfiguredCard(LaunchContext ctx) => Path.Combine(GcFolder(ctx), CardBaseName(ctx) + ".raw");

    /// <summary>
    /// Dolphin always inserts the game's region before the extension of a configured card ("romm-230.raw" becomes
    /// "romm-230.USA.raw"), so that is the file that really holds the save. It is found by name when it exists, and otherwise
    /// worked out from the region letter of the game's ID, so a save downloaded before the first start lands where Dolphin looks.
    /// </summary>
    public static string GameCubeCard(LaunchContext ctx)
    {
        string folder = GcFolder(ctx);
        string name = CardBaseName(ctx);
        if (Directory.Exists(folder))
        {
            List<string> existing = Directory.GetFiles(folder, name + ".*.raw").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            if (existing.Count > 0) return existing[0];
        }
        return Path.Combine(folder, $"{name}.{RegionFolder(GameId(ctx.RomPath))}.raw");
    }

    /// <summary>The region name Dolphin puts in a memory card's file name, from the last letter of the game's ID.</summary>
    internal static string RegionFolder(string? gameId) => gameId is { Length: 4 }
        ? gameId[3] switch
        {
            'E' or 'N' => "USA",
            'J' or 'W' or 'K' or 'Q' or 'T' => "JAP",
            _ => "EUR",
        }
        : "USA";

    public static IReadOnlyList<SaveItem> Items(LaunchContext ctx)
    {
        if (IsWii(ctx))
            return WiiSaveFolder(ctx) is { } folder ? [new SaveItem("autosave", SaveKind.Save, folder, "dolphin", IsFolder: true)] : [];
        return [new SaveItem("autosave", SaveKind.Save, GameCubeCard(ctx), "dolphin")];
    }

    /// <summary>Gives a GameCube game its own memory card in slot A (Wii games keep their saves in Dolphin's Wii storage and need nothing).</summary>
    public static void Configure(LaunchContext ctx, IniFile ini)
    {
        if (IsWii(ctx)) return;
        Directory.CreateDirectory(GcFolder(ctx));
        ini.Set("Core", "SlotA", "1");                       // 1 = a memory card file (Dolphin's default is a shared folder of saves)
        ini.Set("Core", "MemcardAPath", ConfiguredCard(ctx));  // this game's own file; Dolphin adds the region to its name and creates it on first use
    }
}
