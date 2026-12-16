using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Entities;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CardEntity = FinSight.Modules.Finance.Entities.Card;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.Modules.Finance.Repositories;

internal sealed class CardRepository(FinSightDbContext db) : ICardRepository
{
    private DbSet<CardEntity> Cards => db.Set<CardEntity>();

    public Task<CardEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
        => Cards.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

    public Task<List<CardEntity>> ListAsync(long userId, CancellationToken cancellationToken)
        => Cards.AsNoTracking().Where(c => c.UserId == userId).ToListAsync(cancellationToken);

    public async Task<Dictionary<long, CardActivity>> ActivityAsync(long userId, IReadOnlyCollection<CardEntity> cards, DateOnly today, CancellationToken cancellationToken)
    {
        if (cards.Count == 0)
        {
            return [];
        }
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var ids = cards.Select(c => c.Id).ToList();
        var from = cards.Select(c => CardActivityRule.StartDay(c.AmountsUpdatedAt)).Append(monthStart).Min();
        var rows = await db.Set<TransactionEntity>().AsNoTracking()
            .Where(t => t.UserId == userId && t.CardId != null && ids.Contains(t.CardId.Value)
                && t.OccurredOn >= from && t.OccurredOn <= today)
            .Select(t => new { CardId = t.CardId!.Value, t.Type, t.Amount, t.OccurredOn, t.CreatedAt })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<long, CardActivity>();
        foreach (var card in cards)
        {
            decimal net = 0m, spent = 0m;
            var count = 0;
            foreach (var row in rows.Where(r => r.CardId == card.Id))
            {
                if (CardActivityRule.Counts(card.AmountsUpdatedAt, row.OccurredOn, row.CreatedAt))
                {
                    net += CardActivityRule.Signed(row.Type, row.Amount);
                    count++;
                }
                if (row.Type == CategoryType.EXPENSE && row.OccurredOn >= monthStart)
                {
                    spent += row.Amount;
                }
            }
            result[card.Id] = new CardActivity(net, count, spent);
        }
        return result;
    }

    public void Add(CardEntity card) => Cards.Add(card);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
