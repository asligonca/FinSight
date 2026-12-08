using Microsoft.Extensions.Logging;

namespace FinSight.UnitTests.Support;

public sealed record CapturedLog(LogLevel Level, string Message, Exception? Exception);

// Log satırlarını bellekte toplar (NSubstitute ile ILogger.Log<TState> doğrulamak çirkin olurdu)
public sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly List<CapturedLog> _entries = [];

    public IReadOnlyList<CapturedLog> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        lock (_entries)
        {
            _entries.Add(new CapturedLog(logLevel, formatter(state, exception), exception));
        }
    }
}
