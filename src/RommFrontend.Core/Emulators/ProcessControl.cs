using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RommFrontend.Core.Emulators;

/// <summary>Asking a running emulator to close the way each system does it.</summary>
public static class ProcessControl
{
    private const int SigTerm = 15;

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    /// <summary>
    /// Asks the program to quit and returns at once; the caller waits and then forces it if it ignores the request.
    /// Windows: close its main window. Elsewhere: the termination signal, which emulators such as RetroArch treat as "quit and save".
    /// </summary>
    public static void RequestClose(Process process)
    {
        try
        {
            if (OperatingSystem.IsWindows()) process.CloseMainWindow();
            else Kill(process.Id, SigTerm);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or DllNotFoundException or EntryPointNotFoundException)
        {
            // already gone, or there is no way to ask: the caller's forced stop still works
        }
    }
}
