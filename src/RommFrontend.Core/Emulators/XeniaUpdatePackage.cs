namespace RommFrontend.Core.Emulators;

/// <summary>A title update found in a game's folder from the server, waiting to be compared with the others.</summary>
/// <param name="Name">The package's file name, which is the folder Xenia keeps it in. Different updates can share one.</param>
/// <param name="Key">What identifies this copy of it in the notes kept beside the downloads.</param>
/// <param name="ShownName">The downloaded file the player knows it by.</param>
/// <param name="Info">What its header says.</param>
/// <param name="Copy">Writes the whole package to a stream.</param>
internal sealed record XeniaUpdatePackage(string Name, string Key, string ShownName, StfsHeaderInfo Info, Action<Stream> Copy);
