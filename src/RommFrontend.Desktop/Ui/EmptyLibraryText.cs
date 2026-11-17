using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>What the main pages say when there is nothing to list: while the library is syncing that it is, otherwise how to sync it.</summary>
internal static class EmptyLibraryText
{
    public static string Games(InputSource device, bool syncing) => syncing
        ? "Syncing your library…\nYour games will appear here."
        : $"No games yet. Press {ButtonLabels.Name(device, Glyph.Menu)}, then choose Sync library.";

    public static string Collections(InputSource device, bool syncing) => syncing
        ? "Syncing your library…\nYour collections will appear here."
        : $"No collections yet.\nSync the library ({ButtonLabels.Name(device, Glyph.Menu)} menu) to load them from the server.";
}
