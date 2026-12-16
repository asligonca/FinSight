namespace FinSight.Modules.Finance.Dtos;

/// <summary>
/// Balance, CreditLimit and AvailableLimit are the values the user entered by hand at AmountsUpdatedAt.
/// CurrentBalance and CurrentAvailableLimit add the linked transactions recorded since then
/// (expenses lower them, income raises them). UsedAmount and UsagePercent use the current values.
/// </summary>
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
    DateTimeOffset UpdatedAt,
    decimal? CurrentBalance = null,
    decimal? CurrentAvailableLimit = null,
    decimal ChangeSinceUpdate = 0m,
    int TransactionsSinceUpdate = 0,
    decimal SpentThisMonth = 0m);
