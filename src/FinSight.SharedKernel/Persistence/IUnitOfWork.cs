namespace FinSight.SharedKernel.Persistence;

public interface IUnitOfWork
{
    bool InTransaction { get; }

    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);

    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
