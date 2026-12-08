using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.Modules.User.Repositories;

internal sealed class UserRepository(FinSightDbContext db) : IUserRepository
{
    private DbSet<UserEntity> Users => db.Set<UserEntity>();

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken)
        => Users.AnyAsync(u => u.Email == email, cancellationToken);

    public Task<UserEntity?> FindByEmailAsync(string email, CancellationToken cancellationToken)
        => Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public async Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken)
        => await Users.AsNoTracking().Where(u => u.Email == email).Select(u => (long?)u.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<UserEntity?> FindByIdAsync(long id, CancellationToken cancellationToken)
        => await Users.FindAsync([id], cancellationToken);

    public void Add(UserEntity user) => Users.Add(user);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    // JPQL: DELETE FROM User u WHERE u.deletedAt IS NOT NULL AND u.deletedAt < :cutoff (toplu, entity yüklemeden)
    public Task<int> DeleteByDeletedAtBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        // timestamptz parametresi yalnız UTC ofsetli DateTimeOffset kabul eder
        var utcCutoff = cutoff.ToUniversalTime();
        return Users
            .Where(u => u.DeletedAt != null && u.DeletedAt < utcCutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteUnverifiedCreatedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var utcCutoff = cutoff.ToUniversalTime();
        return Users
            .Where(u => !u.EmailVerified && u.CreatedAt < utcCutoff)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
