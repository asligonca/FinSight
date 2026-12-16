namespace FinSight.Modules.Finance.Exceptions;

public sealed class CategoryValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Kategori doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;
}
