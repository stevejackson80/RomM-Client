namespace RommFrontend.Core.Emulators;

/// <summary>
/// One of an emulator's own Linux folders (for example "~/.config/PCSX2"), pointed at a folder inside its install so the
/// emulator keeps everything there and nothing lands in the player's real home. <paramref name="Name"/> is the path below the
/// XDG folder; <paramref name="Target"/> is relative to the install folder ("" = the install folder itself).
/// </summary>
public sealed record DataLink(XdgBase Base, string Name, string Target = "");
