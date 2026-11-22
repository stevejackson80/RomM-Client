using System.IO.Pipes;
using System.Net.Sockets;

namespace RommFrontend.Core.Discord;

/// <summary>Finds the Discord desktop app on this computer: a named pipe on Windows, a socket in the runtime folder on Linux.</summary>
public static class DiscordLocator
{
    public static async Task<IDiscordConnection?> ConnectAsync(CancellationToken ct)
    {
        for (int i = 0; i < 10; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    NamedPipeClientStream pipe = new(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
                    try { await pipe.ConnectAsync(250, ct); }
                    catch { await pipe.DisposeAsync(); continue; }
                    return new StreamConnection(pipe);
                }

                foreach (string folder in SocketFolders())
                {
                    string path = Path.Combine(folder, $"discord-ipc-{i}");
                    if (!File.Exists(path)) continue;
                    Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    try { await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), ct); }
                    catch { socket.Dispose(); continue; }
                    return new StreamConnection(new NetworkStream(socket, ownsSocket: true));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { /* try the next one */ }
        }
        return null;
    }

    private static IEnumerable<string> SocketFolders()
    {
        List<string> bases = new[] { "XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP" }
            .Select(Environment.GetEnvironmentVariable).Where(v => !string.IsNullOrEmpty(v)).Select(v => v!).ToList();
        if (bases.Count == 0 || !bases.Contains("/tmp")) bases.Add("/tmp");
        foreach (string b in bases)
        {
            yield return b;
            yield return Path.Combine(b, "app", "com.discordapp.Discord");   // Flatpak
            yield return Path.Combine(b, "snap.discord");                    // Snap
        }
    }
}
