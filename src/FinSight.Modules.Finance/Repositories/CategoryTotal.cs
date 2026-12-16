using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Repositories;

internal sealed record CategoryTotal(long CategoryId, string Name, string Color, string Icon, CategoryType Type, decimal Total, int Count);
