using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Repositories;

internal sealed record DescriptionCategory(string Description, CategoryType Type, long CategoryId);
