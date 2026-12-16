namespace FinSight.Modules.Finance.Exceptions;

public sealed class TransactionValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("İşlem doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;

    public static TransactionValidationException For(string field, string message)
        => new(new Dictionary<string, List<string>>(StringComparer.Ordinal) { [field] = [message] });
}
