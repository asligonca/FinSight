namespace FinSight.Modules.Finance.Exceptions;

public sealed class CardValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Kart doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;

    public static CardValidationException For(string field, string message)
        => new(new Dictionary<string, List<string>>(StringComparer.Ordinal) { [field] = [message] });
}
