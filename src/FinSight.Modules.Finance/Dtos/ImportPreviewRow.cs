namespace FinSight.Modules.Finance.Dtos;

public sealed record ImportPreviewRow(
    int Line,
    DateOnly? OccurredOn,
    decimal? Amount,
    CategoryType? Type,
    string? Description,
    string? CategoryName,
    long? SuggestedCategoryId,
    bool AlreadyImported,
    bool PossibleDuplicate,
    IReadOnlyList<string> Errors);
