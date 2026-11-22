using System.Text;

namespace RommFrontend.Core.Emulators;

/// <summary>Reads text values from a PlayStation PARAM.SFO file (a small binary table of key/value pairs).</summary>
public static class Sfo
{
    public static string? ReadString(string path, string key)
    {
        try { return ReadString(File.ReadAllBytes(path), key); }
        catch (IOException) { return null; }
    }

    public static string? ReadString(byte[] data, string key)
    {
        // Header: "\0PSF", version, key table offset, data table offset, entry count; then 16-byte entries.
        if (data.Length < 20 || data[0] != 0 || data[1] != 'P' || data[2] != 'S' || data[3] != 'F') return null;
        int keyTable = (int)BitConverter.ToUInt32(data, 8);
        int dataTable = (int)BitConverter.ToUInt32(data, 12);
        int count = (int)BitConverter.ToUInt32(data, 16);
        for (int i = 0; i < count; i++)
        {
            int entry = 20 + i * 16;
            if (entry + 16 > data.Length) return null;
            ushort keyOffset = BitConverter.ToUInt16(data, entry);
            int length = (int)BitConverter.ToUInt32(data, entry + 4);
            int valueOffset = (int)BitConverter.ToUInt32(data, entry + 12);
            int start = keyTable + keyOffset;
            int end = Array.IndexOf(data, (byte)0, start);
            if (start < 0 || end < 0 || Encoding.ASCII.GetString(data, start, end - start) != key) continue;

            int from = dataTable + valueOffset;
            if (from < 0 || from + length > data.Length) return null;
            int stop = Array.IndexOf(data, (byte)0, from, length);
            return Encoding.UTF8.GetString(data, from, (stop < 0 ? length : stop - from));
        }
        return null;
    }
}
