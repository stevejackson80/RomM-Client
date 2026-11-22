using RommFrontend.Core;
using RommFrontend.Core.Api;
using RommFrontend.Core.Saves;

namespace RommFrontend.Desktop.Views;

/// <summary>The game's "delete" options: this computer's saved progress for it, and the downloaded game itself.</summary>
internal sealed class GameDataMenu(AppServices services, MainWindow ui)
{
    /// <summary>The save files this computer holds for the game with its current emulator (empty when the game is not downloaded).</summary>
    internal async Task<(List<SaveItem> Items, string RomPath)> LocalSavesAsync(RommRom rom)
    {
        if (!services.Cache.IsRomCached(rom)) return ([], "");
        if (services.Emulators.GetRequirement(rom.PlatformSlug ?? "", rom.Id) is not { } req) return ([], "");
        string romPath = await services.Cache.EnsureRomAsync(rom, null, CancellationToken.None);   // already downloaded: nothing is fetched
        return (services.Emulators.SaveItemsFor(req, romPath, rom.Id, rom.FsNameNoExt).Where(i => i.Exists).ToList(), romPath);
    }

    public async Task<bool> RemoveLocalSaveAsync(RommRom rom)
    {
        (List<SaveItem>? items, string? romPath) = await LocalSavesAsync(rom);
        if (items.Count == 0 || services.Emulators.GetRequirement(rom.PlatformSlug ?? "", rom.Id) is not { } req) return false;

        string serverHint = services.Client is null ? "" : "\n\nYour RomM server's copy is not touched, so you will be offered it again the next time you play.";
        int go = await ui.ChoiceAsync("Delete local save?",
            $"This removes {rom.Title}'s saved progress from this computer, for the emulator it is set to use. A backup is kept." + serverHint,
            1, ["Delete", "Cancel"]);
        if (go != 0) return false;

        foreach (SaveItem item in items)
            services.Saves.DiscardLocal(rom.Id, new SaveStatus(item, SaveSyncService.Describe(item), null, SaveAction.None));
        services.Emulators.ClearEmulatorSaves(req, romPath, rom.Id);   // the emulator's own folders too
        return true;
    }

    public async Task<bool> RemoveGameAsync(RommRom rom)
    {
        if (!services.Cache.IsRomCached(rom)) return false;
        int go = await ui.ChoiceAsync("Remove the downloaded game?",
            $"This deletes {rom.Title} from this computer to free space. It stays on your RomM server and downloads again when you play it.\n\n" +
            "Saved progress on this computer is kept.",
            1, ["Remove", "Cancel"]);
        if (go != 0) return false;
        services.Cache.RemoveRom(rom);
        return true;
    }
}
