namespace FinSight.Modules.Finance.Dtos;

public sealed record CategoryUpdate(
    CategoryUpdate.Change<string>? Name,
    CategoryUpdate.Change<string>? Color,
    CategoryUpdate.Change<string>? Icon)
{
    public sealed record Change<T>(T Value);

    public bool IsEmpty => Name is null && Color is null && Icon is null;
}
