using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Ticketing.IntegrationTests;

internal sealed record LogEntry(string? Event, LogLevel Level, string Message, Exception? Exception);

/// <summary>
/// Keeps what a service logs and lets a test wait for the next line, which is how a test knows that
/// background work is done without sleeping.
/// </summary>
internal sealed class LogRecorder<T> : ILogger<T>
{
    // A line that never comes fails the test instead of hanging the run.
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    private readonly Channel<LogEntry> _entries = Channel.CreateUnbounded<LogEntry>();

    public Task<LogEntry> NextAsync(CancellationToken cancellationToken) =>
        _entries.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(_patience, cancellationToken);

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        _entries.Writer.TryWrite(new LogEntry(eventId.Name, logLevel, formatter(state, exception), exception));

    public bool IsEnabled(LogLevel logLevel) => true;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;
}
