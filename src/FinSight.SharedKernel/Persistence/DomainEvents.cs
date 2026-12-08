using Microsoft.Extensions.Logging;

namespace FinSight.SharedKernel.Persistence;

// İstek (scope) başına bir kuyruk; UnitOfWork transaction durumunu buradan yönetir.
internal sealed class DomainEvents(ILogger<DomainEvents> logger) : IDomainEvents
{
    private readonly List<QueuedEvent> _queue = [];

    internal bool TransactionActive { get; set; }

    public void Raise<T>(T domainEvent)
        where T : notnull
    {
        if (!TransactionActive)
        {
            // Spring: transaction yoksa @TransactionalEventListener tetiklenmez
            logger.LogDebug("Domain event {EventType} raised outside a transaction and was dropped", typeof(T).Name);
            return;
        }
        _queue.Add(new QueuedEvent(typeof(T), domainEvent));
    }

    internal IReadOnlyList<QueuedEvent> Drain()
    {
        var events = _queue.ToArray();
        _queue.Clear();
        return events;
    }

    internal void Discard() => _queue.Clear();
}

// Olay, Raise<T> çağrısındaki STATİK tipiyle saklanır: handler kaydı IAfterCommitHandler<T> bu tiple eşleşir
internal readonly record struct QueuedEvent(Type EventType, object Event);
