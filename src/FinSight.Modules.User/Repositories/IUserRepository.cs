using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.Modules.User.Repositories;

internal interface IUserRepository
{
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken);

    Task<UserEntity?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken);

    Task<UserEntity?> FindByIdAsync(long id, CancellationToken cancellationToken);

    void Add(UserEntity user);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task<int> DeleteByDeletedAtBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    Task<int> DeleteUnverifiedCreatedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
