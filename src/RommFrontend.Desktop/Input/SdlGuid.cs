namespace RommFrontend.Desktop.Input;

/// <summary>SDL's 16-byte controller GUID.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
internal unsafe struct SdlGuid
{
    public fixed byte Data[16];

    /// <summary>The 32 lower-case hex digits SDL writes a GUID as (and emulators store it as).</summary>
    public readonly string Text()
    {
        char[] chars = new char[32];
        fixed (byte* d = Data)
            for (int i = 0; i < 16; i++) { chars[i * 2] = "0123456789abcdef"[d[i] >> 4]; chars[i * 2 + 1] = "0123456789abcdef"[d[i] & 15]; }
        return new string(chars);
    }
}
