namespace FinSight.Modules.Finance.Dtos;

public sealed record NewCard(
    CardType Type,
    string Name,
    string BankName,
    string? LastFour,
    string Color,
    decimal? Balance,
    decimal? CreditLimit,
    decimal? AvailableLimit);
