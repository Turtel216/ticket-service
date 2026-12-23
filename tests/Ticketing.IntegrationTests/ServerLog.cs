using System.Collections.Concurrent;
using Npgsql;
using Serilog.Core;
using Serilog.Events;

namespace Ticketing.IntegrationTests;

/// <summary>
/// Keeps everything an API host logs, for claims a response cannot prove. Register it as an ILogEventSink on a
/// host variant; Serilog picks it up from there. Start that host after the test's other hosts: the last one to
/// start receives the log lines.
/// </summary>
internal sealed class ServerLog : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public IReadOnlyList<LogEvent> Events => [.. _events];

    /// <summary>The lines that report a deadlock PostgreSQL had to break (error 40P01).</summary>
    public IReadOnlyList<LogEvent> Deadlocks => [.. _events.Where(static line => IsDeadlock(line.Exception))];

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

    // EF Core wraps the error of a failed save, sometimes twice, so look inside as well.
    private static bool IsDeadlock(Exception? exception) => exception switch
    {
        null => false,
        PostgresException { SqlState: PostgresErrorCodes.DeadlockDetected } => true,
        _ => IsDeadlock(exception.InnerException),
    };
}
