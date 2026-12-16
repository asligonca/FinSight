using FinSight.Modules.Finance.Dtos;
using CardEntity = FinSight.Modules.Finance.Entities.Card;

namespace FinSight.Modules.Finance.Repositories;

internal interface ICardRepository
{
    Task<CardEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken);

    Task<List<CardEntity>> ListAsync(long userId, CancellationToken cancellationToken);

    Task<Dictionary<long, CardActivity>> ActivityAsync(long userId, IReadOnlyCollection<CardEntity> cards, DateOnly monthStart, CancellationToken cancellationToken);

    void Add(CardEntity card);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
