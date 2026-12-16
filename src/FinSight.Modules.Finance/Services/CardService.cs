using System.Globalization;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using CardEntity = FinSight.Modules.Finance.Entities.Card;

namespace FinSight.Modules.Finance.Services;

internal sealed class CardService(ICardRepository cards, IUnitOfWork unitOfWork, TimeProvider timeProvider) : ICardService
{
    internal const string NameUniqueConstraint = "uk_cards_user_name";

    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: true);

    public async Task<IReadOnlyList<CardResponse>> ListAsync(long userId, CancellationToken cancellationToken = default)
        => [.. (await cards.ListAsync(userId, cancellationToken))
            .OrderBy(c => c.Name, TurkishOrder)
            .ThenBy(c => c.Id)
            .Select(ToResponse)];

    public async Task<CardResponse> GetAsync(long userId, long cardId, CancellationToken cancellationToken = default)
        => ToResponse(await RequireAsync(userId, cardId, cancellationToken));

    public async Task<CardResponse?> FindAsync(long userId, long cardId, CancellationToken cancellationToken = default)
        => await cards.FindAsync(userId, cardId, cancellationToken) is { } card ? ToResponse(card) : null;

    public Task<CardResponse> CreateAsync(long userId, NewCard card, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            ThrowIfInvalid(CardEntity.ValidateAmounts(card.Type, card.Balance, card.CreditLimit, card.AvailableLimit));
            var entity = CardEntity.Create(userId, card, timeProvider.GetUtcNow());
            cards.Add(entity);
            await SaveAsync(entity.Name, ct);
            return ToResponse(entity);
        }, cancellationToken);

    public Task<CardResponse> UpdateAsync(long userId, long cardId, CardUpdate update, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var entity = await RequireAsync(userId, cardId, ct);

            if (update.ChangesAmounts)
            {
                var type = update.Type?.Value ?? entity.Type;
                var typeChanged = type != entity.Type;
                var balance = update.Balance is not null ? update.Balance.Value : typeChanged ? null : entity.Balance;
                var creditLimit = update.CreditLimit is not null ? update.CreditLimit.Value : typeChanged ? null : entity.CreditLimit;
                var availableLimit = update.AvailableLimit is not null ? update.AvailableLimit.Value : typeChanged ? null : entity.AvailableLimit;
                ThrowIfInvalid(CardEntity.ValidateAmounts(type, balance, creditLimit, availableLimit));
                entity.SetAmounts(type, balance, creditLimit, availableLimit, timeProvider.GetUtcNow());
            }
            if (update.Name is not null)
            {
                entity.Rename(update.Name.Value);
            }
            if (update.BankName is not null)
            {
                entity.ChangeBankName(update.BankName.Value);
            }
            if (update.LastFour is not null)
            {
                entity.ChangeLastFour(update.LastFour.Value);
            }
            if (update.Color is not null)
            {
                entity.ChangeColor(update.Color.Value);
            }

            await SaveAsync(entity.Name, ct);
            return ToResponse(entity);
        }, cancellationToken);

    private static void ThrowIfInvalid(Dictionary<string, List<string>> errors)
    {
        if (errors.Count > 0)
        {
            throw new CardValidationException(errors);
        }
    }

    private async Task SaveAsync(string name, CancellationToken ct)
    {
        try
        {
            await cards.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, NameUniqueConstraint))
        {
            throw new CardNameTakenException(name);
        }
    }

    private async Task<CardEntity> RequireAsync(long userId, long cardId, CancellationToken ct)
        => await cards.FindAsync(userId, cardId, ct) ?? throw new CardNotFoundException(cardId);

    internal static CardResponse ToResponse(CardEntity c)
        => new(
            c.Id,
            c.Type,
            c.Name,
            c.BankName,
            c.LastFour,
            c.Color,
            c.Balance,
            c.CreditLimit,
            c.AvailableLimit,
            c.UsedAmount,
            c.UsagePercent,
            c.AmountsUpdatedAt,
            c.CreatedAt,
            c.UpdatedAt);
}
