using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Reads single files out of a disc image (ISO 9660) without unpacking it, enough to find a game's PARAM.SFO inside a PS3 ISO.
/// Only the plain (primary volume) directory tree is read, which is what PS3 images use.
/// </summary>
public static class Iso9660
{
    private const int Sector = 2048;

    /// <summary>The bytes of a file at <paramref name="path"/> (like <c>PS3_GAME/PARAM.SFO</c>), or null if it isn't there or the image is not an ISO. Files over <paramref name="maxBytes"/> are not read.</summary>
    public static byte[]? ReadFile(string isoPath, string path, int maxBytes = 1 << 20)
    {
        try
        {
            using (FileStream f = new(isoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[]? pvd = ReadAt(f, 16L * Sector, Sector);
                if (pvd is null || pvd[0] != 1 || Encoding.ASCII.GetString(pvd, 1, 5) != "CD001") return null;

                // The root directory record sits at offset 156 of the primary volume descriptor.
                uint lba = BitConverter.ToUInt32(pvd, 158);
                uint length = BitConverter.ToUInt32(pvd, 166);
                string[] parts = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    (bool IsDir, uint Lba, uint Length)? entry = Find(f, lba, length, parts[i]);
                    if (entry is null) return null;
                    (bool isDir, uint entryLba, uint entryLength) = entry.Value;
                    bool last = i == parts.Length - 1;
                    if (isDir == last) return null;                      // a folder where a file is wanted, or the other way round
                    if (!last) { lba = entryLba; length = entryLength; continue; }
                    return entryLength > maxBytes ? null : ReadAt(f, (long)entryLba * Sector, (int)entryLength);
                }
                return null;
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static (bool IsDir, uint Lba, uint Length)? Find(FileStream f, uint lba, uint length, string name)
    {
        if (length == 0 || length > 16 << 20) return null;
        byte[]? dir = ReadAt(f, (long)lba * Sector, (int)length);
        if (dir is null) return null;
        int pos = 0;
        while (pos < dir.Length)
        {
            byte size = dir[pos];
            if (size == 0) { pos = (pos / Sector + 1) * Sector; continue; }   // records never cross a sector: skip the padding
            if (pos + size > dir.Length || size < 34) return null;
            byte nameLength = dir[pos + 32];
            string entryName = Encoding.ASCII.GetString(dir, pos + 33, nameLength);
            int semicolon = entryName.IndexOf(';');
            if (semicolon >= 0) entryName = entryName[..semicolon];       // "PARAM.SFO;1"
            if (entryName.TrimEnd('.').Equals(name, StringComparison.OrdinalIgnoreCase))
                return ((dir[pos + 25] & 2) != 0, BitConverter.ToUInt32(dir, pos + 2), BitConverter.ToUInt32(dir, pos + 10));
            pos += size;
        }
        return null;
    }

    private static byte[]? ReadAt(FileStream f, long offset, int count)
    {
        if (offset < 0 || offset + count > f.Length) return null;
        f.Seek(offset, SeekOrigin.Begin);
        byte[] buffer = new byte[count];
        f.ReadExactly(buffer);
        return buffer;
    }
}
