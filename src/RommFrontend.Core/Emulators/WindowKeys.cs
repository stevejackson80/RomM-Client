using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RommFrontend.Core.Emulators;

/// <summary>
/// Presses a key combination in an emulator that has no command-line way to do something (such as saving a state when it
/// closes). Keys are only sent while that emulator's window has the keyboard focus, so they can never land in another program.
/// </summary>
public static class WindowKeys
{
    public const ushort Ctrl = 0x11, Shift = 0x10, Alt = 0x12;
    public static ushort F(int n) => (ushort)(0x6F + n);   // F1 = 0x70

    /// <summary>
    /// Presses and releases the keys together (modifiers first). The emulator's window is brought to the front first if it
    /// isn't (it just started, or something took the focus); if it still isn't in front, nothing is sent and false is returned.
    /// </summary>
    public static bool SendChord(Process process, params ushort[] keys)
    {
        if (!OperatingSystem.IsWindows()) return false;   // synthesised key presses are only implemented for Windows
        if (!IsForeground(process))
        {
            try { process.Refresh(); BringToFront(process.MainWindowHandle); }
            catch (InvalidOperationException) { return false; }
            Thread.Sleep(250);
            if (!IsForeground(process)) return false;
        }

        List<Input> inputs = new();
        foreach (ushort k in keys) inputs.Add(Key(k, up: false));
        foreach (ushort k in keys.Reverse()) inputs.Add(Key(k, up: true));
        return SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Input>()) == inputs.Count;
    }

    /// <summary>True when the process owns the window that currently has the keyboard focus.</summary>
    public static bool IsForeground(Process process)
    {
        if (!OperatingSystem.IsWindows()) return false;
        nint hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        GetWindowThreadProcessId(hwnd, out int pid);
        return pid == process.Id;
    }

    /// <summary>Brings a window to the foreground even when Windows' foreground lock would refuse (same trick the frontend uses at launch).</summary>
    private static void BringToFront(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        if (IsIconic(window)) ShowWindow(window, 9);
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        try
        {
            nint fg = GetForegroundWindow();
            uint fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
            uint me = GetCurrentThreadId();
            bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
            try { BringWindowToTop(window); SetForegroundWindow(window); }
            finally { if (attached) AttachThreadInput(me, fgThread, false); }
        }
        finally { keybd_event(0x12, 0, 2, UIntPtr.Zero); }
    }

    private static Input Key(ushort vk, bool up) => new()
    {
        Type = 1,
        Union = new InputUnion { Keyboard = new KeyboardInput { VirtualKey = vk, Flags = up ? 0x0002u : 0u } },
    };

    /// <summary>One Windows SendInput record (a keyboard or mouse event).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputUnion Union; }

    /// <summary>The keyboard or mouse part of a Windows SendInput record, which share the same space.</summary>
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;   // makes the union the size Windows expects
    }

    /// <summary>The keyboard event inside a Windows SendInput record.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort VirtualKey, ScanCode; public uint Flags, Time; public UIntPtr ExtraInfo; }

    /// <summary>The mouse event inside a Windows SendInput record (here only to make the union the size Windows expects).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out int processId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
}
