using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.SharedKernel.Persistence;

internal sealed class UnitOfWork(
    FinSightDbContext db,
    DomainEvents events,
    IServiceProvider services,
    ILogger<UnitOfWork> logger) : IUnitOfWork
{
    private int _depth;
    private bool _rollbackOnly;

    public bool InTransaction => _depth > 0;

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        if (_depth > 0)
        {
            return await JoinAsync(work, cancellationToken);
        }

        T result;
        await using (var tx = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            _depth = 1;
            _rollbackOnly = false;
            events.TransactionActive = true;
            try
            {
                result = await work(cancellationToken);
                // JPA commit anında flush eder; EF'te değişiklikler burada yazılır
                await db.SaveChangesAsync(cancellationToken);
                if (_rollbackOnly)
                {
                    // Spring UnexpectedRollbackException: iç katılımcı hata aldı, dış katman yutup devam etti
                    throw new InvalidOperationException(
                        "Transaction was marked rollback-only because a nested unit of work failed; it cannot be committed");
                }
                await tx.CommitAsync(cancellationToken);
            }
            catch
            {
                await RollbackAsync(tx);
                throw;
            }
            finally
            {
                _depth = 0;
                events.TransactionActive = false;
            }
        }

        // Commit tamam: olaylar artık dağıtılabilir. Transaction kapalı; handler'lar kendi DB işini ayrıca yapar.
        await DispatchAsync(events.Drain());
        return result;
    }

    public async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        => await ExecuteAsync<object?>(async ct =>
        {
            await work(ct);
            return null;
        }, cancellationToken);

    private async Task<T> JoinAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        try
        {
            return await work(ct);
        }
        catch
        {
            // Katılan işlem başarısız: dış transaction artık yalnızca geri alınabilir (Spring rollback-only)
            _rollbackOnly = true;
            throw;
        }
    }

    private async Task RollbackAsync(IDbContextTransaction tx)
    {
        events.Discard();
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            // Bağlantı zaten kopmuş olabilir; asıl hata korunur
            logger.LogDebug(e, "Rollback failed");
        }
        // Başarısız işlemden kalan izlenen entity'ler sonraki sorguları bozmasın
        db.ChangeTracker.Clear();
    }

    private static readonly System.Reflection.MethodInfo DispatchOneMethod =
        typeof(UnitOfWork).GetMethod(nameof(DispatchOneAsync), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private async Task DispatchAsync(IReadOnlyList<QueuedEvent> queued)
    {
        foreach (var queuedEvent in queued)
        {
            var task = (Task)DispatchOneMethod.MakeGenericMethod(queuedEvent.EventType).Invoke(this, [queuedEvent.Event])!;
            await task;
        }
    }

    private async Task DispatchOneAsync<TEvent>(TEvent domainEvent)
        where TEvent : notnull
    {
        // Aynı olayın birden çok dinleyicisi olabilir; biri hata verirse diğerleri yine çalışır
        foreach (var handler in services.GetServices<IAfterCommitHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync(domainEvent, CancellationToken.None);
            }
            catch (Exception e)
            {
                // Java: log.error("...gönderilemedi, userId={}", userId, e) — e-posta ve ham token loglanmaz
                if (domainEvent is IHasUserId withUser)
                {
                    logger.LogError(e, "After-commit handler {Handler} failed for event {EventType}, userId={UserId}",
                        handler.GetType().Name, typeof(TEvent).Name, withUser.UserId);
                }
                else
                {
                    logger.LogError(e, "After-commit handler {Handler} failed for event {EventType}",
                        handler.GetType().Name, typeof(TEvent).Name);
                }
            }
        }
    }
}
