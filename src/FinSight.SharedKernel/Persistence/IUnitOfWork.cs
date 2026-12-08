namespace FinSight.SharedKernel.Persistence;

// Java @Transactional karşılığı (REQUIRED): en dış çağrı transaction açar, iç içe çağrılar ona KATILIR.
public interface IUnitOfWork
{
    // Aktif transaction var mı (iç içe katılma ve olay kuyruğu için)
    bool InTransaction { get; }

    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);

    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
