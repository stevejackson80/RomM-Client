using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RommFrontend.Desktop.Services;

/// <summary>
/// Puts a newly started emulator's window in front and gives it keyboard/controller focus. Windows refuses to let a
/// process take the foreground when it was not started by the active window, and this window (full screen, under the
/// "Playing" dialog) is still up while the emulator opens, so without this the emulator could open behind it.
/// </summary>
internal static class WindowFocus
{
    /// <summary>
    /// Waits for the process to show a window, then brings it forward. Gives up quietly after <paramref name="timeout"/>
    /// or when the process exits. Some emulators (RetroArch) re-create their window when going fullscreen, so the
    /// window is checked again for a few seconds and re-focused if something else took the foreground.
    /// </summary>
    public static async Task BringToFrontAsync(Process process, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows()) return;   // other systems' window managers put a newly started window in front themselves
        DateTime deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        DateTime settleUntil = DateTime.MinValue;
        try
        {
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                if (process.HasExited) return;
                process.Refresh();
                nint h = process.MainWindowHandle;
                if (h != IntPtr.Zero && IsWindowVisible(h))
                {
                    if (GetForegroundWindow() != h) Force(h);
                    if (settleUntil == DateTime.MinValue) settleUntil = DateTime.UtcNow + TimeSpan.FromSeconds(4);
                    else if (DateTime.UtcNow >= settleUntil) return;
                }
                await Task.Delay(200, ct);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            // the process went away or was closed while we waited: nothing to focus
        }
    }

    /// <summary>Brings a window to the foreground even when Windows' foreground lock would normally refuse.</summary>
    public static void Force(IntPtr window)
    {
        if (IsIconic(window)) ShowWindow(window, SwRestore);

        // A synthetic Alt press marks this process as having just received input, which lifts the foreground lock.
        keybd_event(VkMenu, 0, 0, UIntPtr.Zero);
        try
        {
            nint foreground = GetForegroundWindow();
            uint foregroundThread = foreground == IntPtr.Zero ? 0 : GetWindowThreadProcessId(foreground, out _);
            uint thisThread = GetCurrentThreadId();
            bool attached = foregroundThread != 0 && foregroundThread != thisThread && AttachThreadInput(thisThread, foregroundThread, true);
            try
            {
                BringWindowToTop(window);
                SetForegroundWindow(window);
            }
            finally
            {
                if (attached) AttachThreadInput(thisThread, foregroundThread, false);
            }
        }
        finally { keybd_event(VkMenu, 0, KeyEventKeyUp, UIntPtr.Zero); }
    }

    public static IntPtr Foreground => GetForegroundWindow();

    private const int SwRestore = 9;
    private const byte VkMenu = 0x12;
    private const uint KeyEventKeyUp = 0x0002;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}
