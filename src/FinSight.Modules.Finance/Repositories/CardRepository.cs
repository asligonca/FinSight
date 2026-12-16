using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CardEntity = FinSight.Modules.Finance.Entities.Card;

namespace FinSight.Modules.Finance.Repositories;

internal sealed class CardRepository(FinSightDbContext db) : ICardRepository
{
    private DbSet<CardEntity> Cards => db.Set<CardEntity>();

    public Task<CardEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Cards.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

    public Task<List<CardEntity>> ListAsync(long userId, CancellationToken cancellationToken)
        => Cards.AsNoTracking().Where(c => c.UserId == userId).ToListAsync(cancellationToken);

    public void Add(CardEntity card) => Cards.Add(card);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
