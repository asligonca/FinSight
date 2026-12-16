namespace FinSight.Modules.Finance.Dtos;

public sealed record CardUpdate(
    CardUpdate.Change<CardType>? Type,
    CardUpdate.Change<string>? Name,
    CardUpdate.Change<string>? BankName,
    CardUpdate.Change<string?>? LastFour,
    CardUpdate.Change<string>? Color,
    CardUpdate.Change<decimal?>? Balance,
    CardUpdate.Change<decimal?>? CreditLimit,
    CardUpdate.Change<decimal?>? AvailableLimit)
{
    public sealed record Change<T>(T Value);

    public bool ChangesAmounts => Type is not null || Balance is not null || CreditLimit is not null || AvailableLimit is not null;
}
