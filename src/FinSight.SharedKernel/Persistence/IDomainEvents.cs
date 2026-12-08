namespace FinSight.SharedKernel.Persistence;

// Java ApplicationEventPublisher.publishEvent karşılığı. Olay HEMEN işlenmez: kuyruğa alınır, en dış transaction
// COMMIT olduktan sonra IAfterCommitHandler<T> kayıtlarına dağıtılır (Spring @TransactionalEventListener AFTER_COMMIT).
public interface IDomainEvents
{
    // Aktif transaction yoksa olay işlenmez (Spring fallbackExecution=false); sessizce düşer
    void Raise<T>(T domainEvent)
        where T : notnull;
}

// Commit sonrası çalışır. Hatası işlemi geri ALMAZ (commit zaten oldu), dağıtıcı tarafından yakalanıp loglanır.
public interface IAfterCommitHandler<in T>
{
    Task HandleAsync(T domainEvent, CancellationToken cancellationToken);
}

// Dağıtıcı log satırına yalnız userId eklesin diye olay isteğe bağlı bunu uygular (e-posta/token loga girmez)
public interface IHasUserId
{
    long UserId { get; }
}
