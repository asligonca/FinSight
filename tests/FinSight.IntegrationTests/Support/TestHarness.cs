using FinSight.IntegrationTests.Support.Models;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace FinSight.IntegrationTests.Support;

// Gerçek DbContext + UnitOfWork + olay dağıtıcısı, tek test veritabanına bağlı küçük DI kabı
public sealed class TestHarness : IAsyncDisposable
{
    private readonly ServiceProvider _root;

    private TestHarness(ServiceProvider root, FakeTimeProvider clock, ListLoggerProvider logs)
    {
        _root = root;
        Clock = clock;
        Logs = logs;
    }

    public FakeTimeProvider Clock { get; }

    public ListLoggerProvider Logs { get; }

    public static TestHarness Create(
        TestDatabase database,
        string? modelNamespace = Variants.Valid,
        Action<IServiceCollection>? configure = null,
        DateTimeOffset? now = null)
    {
        var clock = new FakeTimeProvider(now ?? new DateTimeOffset(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero));
        var logs = new ListLoggerProvider();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Debug));
        services.AddFinSightPersistence(database.ConnectionString);
        if (modelNamespace is not null)
        {
            services.AddEntityConfigurations(typeof(TestHarness).Assembly, Variants.Only(modelNamespace));
        }
        configure?.Invoke(services);
        return new TestHarness(services.BuildServiceProvider(validateScopes: true), clock, logs);
    }

    public AsyncServiceScope CreateScope() => _root.CreateAsyncScope();

    public ValueTask DisposeAsync() => _root.DisposeAsync();
}

public sealed record LogEntry(LogLevel Level, string Category, string Message, Exception? Exception);

public sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly List<LogEntry> _entries = [];

    public IReadOnlyList<LogEntry> Entries
    {
        get
        {
            lock (_entries)
            {
                return [.. _entries];
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new ListLogger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class ListLogger(ListLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner._entries)
            {
                owner._entries.Add(new LogEntry(logLevel, category, formatter(state, exception), exception));
            }
        }
    }
}
