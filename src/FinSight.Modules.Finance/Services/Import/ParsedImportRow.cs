using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Services.Import;

internal sealed record ParsedImportRow(
    int Line,
    DateOnly? OccurredOn,
    decimal? Amount,
    CategoryType? Type,
    string? Description,
    string? CategoryName,
    IReadOnlyList<string> Errors);
