using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services;

public interface ICardService
{
    Task<IReadOnlyList<CardResponse>> ListAsync(long userId, CancellationToken cancellationToken = default);

    Task<CardResponse> GetAsync(long userId, long cardId, CancellationToken cancellationToken = default);

    Task<CardResponse?> FindAsync(long userId, long cardId, CancellationToken cancellationToken = default);

    Task<CardResponse> CreateAsync(long userId, NewCard card, CancellationToken cancellationToken = default);

    Task<CardResponse> UpdateAsync(long userId, long cardId, CardUpdate update, CancellationToken cancellationToken = default);
}
