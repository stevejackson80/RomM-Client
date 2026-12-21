using Microsoft.Extensions.Logging;

namespace RommClient.Api.Tests;

/// <summary>A logger that keeps each entry's level and message, for tests about what is logged and in what order.</summary>
internal sealed class RecordingLogger : ILogger
{
    /// <summary>Every entry so far, in the order they were logged.</summary>
    public List<(LogLevel Level, string Message)> Entries { get; } = new();

    /// <summary>Scopes are not recorded.</summary>
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <summary>Every level is recorded.</summary>
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <summary>Keeps the entry's level and formatted message.</summary>
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
