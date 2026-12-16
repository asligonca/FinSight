namespace FinSight.Modules.Budget.Exceptions;

public sealed class BudgetValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Bütçe doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;

    public static BudgetValidationException For(string field, string message)
        => new(new Dictionary<string, List<string>>(StringComparer.Ordinal) { [field] = [message] });
}
