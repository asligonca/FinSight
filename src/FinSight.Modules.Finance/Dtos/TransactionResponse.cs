namespace FinSight.Modules.Finance.Dtos;

public sealed record TransactionResponse(
    long Id,
    CategoryType Type,
    decimal Amount,
    DateOnly OccurredOn,
    long CategoryId,
    string CategoryName,
    string CategoryColor,
    string CategoryIcon,
    bool CategoryArchived,
    string? Description,
    TransactionSource Source,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long? CardId = null,
    string? CardName = null,
    string? CardColor = null);
