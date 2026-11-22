namespace RommFrontend.Core.Discord;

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
