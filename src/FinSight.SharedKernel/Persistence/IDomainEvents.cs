namespace FinSight.SharedKernel.Persistence;

public interface IDomainEvents
{
    void Raise<T>(T domainEvent)
        where T : notnull;
}

public interface IAfterCommitHandler<in T>
{
    Task HandleAsync(T domainEvent, CancellationToken cancellationToken);
}

public interface IHasUserId
{
    long UserId { get; }
}
