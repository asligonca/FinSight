namespace FinSight.Modules.Finance.Dtos;

public sealed record CategoryListQuery(CategoryType? Type = null, bool IncludeArchived = false);
