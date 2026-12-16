namespace FinSight.Modules.Analytics.Exceptions;

public sealed class AnalyticsValidationException(IReadOnlyDictionary<string, List<string>> errors) : Exception("Analiz doğrulaması başarısız")
{
    public IReadOnlyDictionary<string, List<string>> Errors { get; } = errors;

    public static AnalyticsValidationException For(string field, string message)
        => new(new Dictionary<string, List<string>>(StringComparer.Ordinal) { [field] = [message] });
}
