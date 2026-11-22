using System.Text;
using System.Text.Json;

namespace RommFrontend.Core.Discord;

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
