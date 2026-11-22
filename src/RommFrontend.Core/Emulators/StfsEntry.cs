namespace RommFrontend.Core.Emulators;

/// <summary>One file or folder inside an Xbox 360 package.</summary>
/// <param name="Name">Its name (no folders in it).</param>
/// <param name="IsDirectory">A folder.</param>
/// <param name="Contiguous">Its blocks follow one another (otherwise they are found by following the hash table's chain).</param>
/// <param name="AllocatedBlocks">How many 4 KB blocks it takes.</param>
/// <param name="StartBlock">Its first block.</param>
/// <param name="ParentIndex">The entry of the folder it is in (0xFFFF for the top).</param>
/// <param name="Length">Its size in bytes.</param>
public sealed record StfsEntry(string Name, bool IsDirectory, bool Contiguous, int AllocatedBlocks, int StartBlock, int ParentIndex, long Length);
