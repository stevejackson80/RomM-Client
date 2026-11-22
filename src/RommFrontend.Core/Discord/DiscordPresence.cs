using System.Diagnostics;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using RommFrontend.Core.Storage;

namespace RommFrontend.Core.Discord;

/// <summary>What the player is doing, as shown on their Discord profile.</summary>
public sealed record PresenceInfo(string Game, string Platform, string Emulator, DateTimeOffset StartedAt);

/// <summary>One open conversation with the Discord desktop app.</summary>
public interface IDiscordConnection : IAsyncDisposable
{
    Task WriteAsync(int opcode, string json, CancellationToken ct);
    Task<(int Opcode, string Json)> ReadAsync(CancellationToken ct);
}

/// <summary>Opens a connection, or returns null when Discord is not running.</summary>
public delegate Task<IDiscordConnection?> DiscordConnector(CancellationToken ct);

/// <summary>The messages Discord's local IPC speaks: a 4-byte opcode, a 4-byte length (both little endian) and a JSON body.</summary>
public static class DiscordFrames
{
    public const int Handshake = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;

    public static byte[] Encode(int opcode, string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] bytes = new byte[8 + body.Length];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(bytes.AsSpan(4, 4), body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    public static async Task<(int Opcode, string Json)> ReadAsync(Stream stream, CancellationToken ct)
    {
        byte[] header = new byte[8];
        await stream.ReadExactlyAsync(header, ct);
        int opcode = BitConverter.ToInt32(header, 0);
        int length = BitConverter.ToInt32(header, 4);
        if (length is < 0 or > 1 << 20) throw new IOException("Discord sent a message that is too large.");
        byte[] body = new byte[length];
        await stream.ReadExactlyAsync(body, ct);
        return (opcode, Encoding.UTF8.GetString(body));
    }

    public static string HandshakeJson(string applicationId)
    {
        using (MemoryStream ms = new())
        {
            using (Utf8JsonWriter w = new(ms))
            {
                w.WriteStartObject();
                w.WriteNumber("v", 1);
                w.WriteString("client_id", applicationId);
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    /// <summary>The SET_ACTIVITY request; a null <paramref name="info"/> clears the activity.</summary>
    public static string ActivityJson(PresenceInfo? info, int processId, string nonce)
    {
        using (MemoryStream ms = new())
        {
            using (Utf8JsonWriter w = new(ms))
            {
                w.WriteStartObject();
                w.WriteString("cmd", "SET_ACTIVITY");
                w.WriteStartObject("args");
                w.WriteNumber("pid", processId);
                if (info is null) w.WriteNull("activity");
                else
                {
                    w.WriteStartObject("activity");
                    w.WriteNumber("type", 0);   // "Playing"
                    w.WriteString("details", Clip(info.Game));
                    w.WriteString("state", Clip(string.IsNullOrWhiteSpace(info.Platform) ? info.Emulator : $"{info.Platform} on {info.Emulator}"));
                    w.WriteStartObject("timestamps");
                    w.WriteNumber("start", info.StartedAt.ToUnixTimeSeconds());
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                w.WriteEndObject();
                w.WriteString("nonce", nonce);
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    /// <summary>Discord accepts two to 128 characters in each line.</summary>
    internal static string Clip(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length < 2) s = s.PadRight(2, '.');
        return s.Length <= 128 ? s : s[..127] + "…";
    }
}

/// <summary>A connection over a pipe or socket stream.</summary>
internal sealed class StreamConnection(Stream stream) : IDiscordConnection
{
    public async Task WriteAsync(int opcode, string json, CancellationToken ct)
    {
        await stream.WriteAsync(DiscordFrames.Encode(opcode, json), ct);
        await stream.FlushAsync(ct);
    }

    public Task<(int Opcode, string Json)> ReadAsync(CancellationToken ct) => DiscordFrames.ReadAsync(stream, ct);

    public ValueTask DisposeAsync() => stream.DisposeAsync();
}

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

/// <summary>
/// Shows the game being played on the player's Discord profile ("Playing RomM Client": the game, the emulator and how long). Off
/// unless the player turns it on, and never in the way: if Discord is not running, or goes away, the game carries on and the
/// status simply is not shown.
/// </summary>
public sealed class DiscordPresence : IDisposable
{
    /// <summary>
    /// The application registered for this app at the Discord developer portal. Its name is what Discord shows after "Playing".
    /// An id in <see cref="AppSettings.DiscordApplicationId"/> overrides it.
    /// </summary>
    public const string DefaultApplicationId = "1570871176295878787";

    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(15);

    private readonly Func<AppSettings> _settings;
    private readonly DiscordConnector _connector;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _send = new(1, 1);
    private PresenceInfo? _current;
    private IDiscordConnection? _connection;
    private string? _connectedAs;
    private CancellationTokenSource? _retry;
    private bool _disposed;
    private int _generation;

    private readonly string _defaultId;

    public DiscordPresence(Func<AppSettings> settings, DiscordConnector? connector = null, string? defaultApplicationId = null)
    {
        _settings = settings;
        _connector = connector ?? DiscordLocator.ConnectAsync;
        _defaultId = defaultApplicationId ?? DefaultApplicationId;
    }

    /// <summary>The application id in use, or empty when none has been set up.</summary>
    public string ApplicationId => !string.IsNullOrWhiteSpace(_settings().DiscordApplicationId) ? _settings().DiscordApplicationId.Trim() : _defaultId;

    /// <summary>True when this build knows which Discord application to show the game under.</summary>
    public bool IsAvailable => ApplicationId.Length > 0;

    public bool Enabled => _settings().DiscordPresence && IsAvailable;

    /// <summary>A game started (or is running): show it. Does nothing unless the player turned this on.</summary>
    public void Playing(PresenceInfo info)
    {
        lock (_gate) { _current = info; _generation++; }   // a pending removal from the game before no longer applies
        Pending = PushAsync();
    }

    /// <summary>The game closed: remove the status.</summary>
    public void Clear()
    {
        lock (_gate) { _current = null; _generation++; }
        Pending = PushAsync();
    }

    /// <summary>
    /// The game closed: remove the status after a short wait, unless another game starts first. Discord also notices the emulator
    /// by itself ("Playing RetroArch") and takes a few seconds to see it has gone, so removing the status at once let that show.
    /// </summary>
    public void ClearAfter(TimeSpan delay)
    {
        int generation;
        lock (_gate) generation = ++_generation;
        Pending = Task.Run(async () =>
        {
            try { await Task.Delay(delay); } catch (OperationCanceledException) { return; }
            lock (_gate) { if (_generation != generation || _disposed) return; _current = null; }
            await PushAsync();
        });
    }

    /// <summary>The player turned the setting on or off: show or remove the status of a game that is already running.</summary>
    public void SettingChanged() => Pending = PushAsync();

    /// <summary>The latest update being sent (the tests wait for it).</summary>
    internal Task Pending { get; private set; } = Task.CompletedTask;

    private async Task PushAsync()
    {
        try
        {
            await _send.WaitAsync();
            try { await PushCoreAsync(); }
            finally { _send.Release(); }
        }
        catch (Exception) { /* a status that does not show is never a reason to disturb the game */ }
    }

    private async Task PushCoreAsync()
    {
        if (_disposed) return;
        PresenceInfo? wanted;
        lock (_gate) wanted = Enabled ? _current : null;

        if (wanted is null)
        {
            StopRetrying();
            if (_connection is null) return;   // nothing is showing, so there is nothing to remove
            await TryWriteAsync(null);
            if (_current is null || !Enabled) await DisconnectAsync();
            return;
        }

        await TryWriteAsync(wanted);
        StartRetrying();   // while the game runs, look again every so often: Discord may be started (or restarted) later
    }

    private async Task<bool> TryWriteAsync(PresenceInfo? info)
    {
        using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(4)))
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (_connection is null || _connectedAs != ApplicationId)
                    {
                        await DisconnectAsync();
                        if (info is null) return false;
                        if (!await OpenAsync(cts.Token)) return false;
                    }
                    await _connection!.WriteAsync(DiscordFrames.Frame, DiscordFrames.ActivityJson(info, Environment.ProcessId, Guid.NewGuid().ToString("N")), cts.Token);
                    await _connection.ReadAsync(cts.Token);   // Discord answers each request; read it so the pipe never fills up
                    return true;
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException or JsonException)
                {
                    await DisconnectAsync();   // it went away (Discord restarted): open it again once
                }
            }
            return false;
        }
    }

    private async Task<bool> OpenAsync(CancellationToken ct)
    {
        IDiscordConnection? connection = await _connector(ct);
        if (connection is null) return false;
        try
        {
            await connection.WriteAsync(DiscordFrames.Handshake, DiscordFrames.HandshakeJson(ApplicationId), ct);
            // The first answer is READY (or an error, if the application id is not one Discord knows).
            (int opcode, string? json) = await connection.ReadAsync(ct);
            if (opcode == DiscordFrames.Close || json.Contains("\"evt\":\"ERROR\"", StringComparison.Ordinal))
            {
                await connection.DisposeAsync();
                return false;
            }
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
        _connection = connection;
        _connectedAs = ApplicationId;
        return true;
    }

    private async Task DisconnectAsync()
    {
        IDiscordConnection? connection = _connection;
        _connection = null;
        _connectedAs = null;
        if (connection is null) return;
        try { await connection.DisposeAsync(); } catch (Exception) { }
    }

    private void StartRetrying()
    {
        lock (_gate)
        {
            if (_retry is not null) return;
            _retry = new CancellationTokenSource();
            CancellationToken token = _retry.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        await Task.Delay(RetryEvery, token);
                        await PushAsync();
                    }
                }
                catch (OperationCanceledException) { }
            }, token);
        }
    }

    private void StopRetrying()
    {
        lock (_gate)
        {
            _retry?.Cancel();
            _retry = null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        StopRetrying();
        try
        {
            if (_connection is not null)
            {
                using (CancellationTokenSource cts = new(TimeSpan.FromSeconds(1)))
                {
                    _connection.WriteAsync(DiscordFrames.Frame, DiscordFrames.ActivityJson(null, Environment.ProcessId, Guid.NewGuid().ToString("N")), cts.Token).Wait(cts.Token);
                    _connection.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(1));
                }
            }
        }
        catch (Exception) { }
        _connection = null;
    }
}
