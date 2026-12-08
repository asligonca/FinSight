using FinSight.SharedKernel.Persistence;

namespace FinSight.UnitTests.Support;

// Birim testlerinde transaction yok: iş doğrudan çalışır (Java @Transactional'ın Mockito testlerindeki hali: etkisiz)
public sealed class PassThroughUnitOfWork : IUnitOfWork
{
    public bool InTransaction => false;

    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        => work(cancellationToken);

    public Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        => work(cancellationToken);
}
