namespace RommFrontend.Core.Discord;

/// <summary>One open conversation with the Discord desktop app.</summary>
public interface IDiscordConnection : IAsyncDisposable
{
    Task WriteAsync(int opcode, string json, CancellationToken ct);
    Task<(int Opcode, string Json)> ReadAsync(CancellationToken ct);
}
