namespace FinSight.Modules.Finance.Dtos;

public sealed record CardResponse(
    long Id,
    CardType Type,
    string Name,
    string BankName,
    string? LastFour,
    string Color,
    decimal? Balance,
    decimal? CreditLimit,
    decimal? AvailableLimit,
    decimal? UsedAmount,
    decimal? UsagePercent,
    DateTimeOffset AmountsUpdatedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
