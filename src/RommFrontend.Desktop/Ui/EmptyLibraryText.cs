using RommFrontend.Core.Input;

namespace RommFrontend.Desktop.Ui;

/// <summary>What the main pages say when there is nothing to list: while the library is syncing that it is, otherwise how to sync it.</summary>
internal static class EmptyLibraryText
{
    public static string Games(InputSource device, bool syncing) => syncing
        ? "Syncing your library…\nYour games will appear here."
        : $"No games yet. Press {ButtonLabels.Name(device, Glyph.Menu)}, then choose Sync library.";

    /// <param name="problem">Why the last sync could not read the collections, when it could not (see <c>LibrarySnapshot.CollectionsProblem</c>).</param>
    public static string Collections(InputSource device, bool syncing, string? problem = null) => syncing
        ? "Syncing your library…\nYour collections will appear here."
        : problem is { Length: > 0 }
            ? "Collections could not be loaded.\n" + problem
            : $"No collections yet.\nSync the library ({ButtonLabels.Name(device, Glyph.Menu)} menu) to load them from the server.";
}
