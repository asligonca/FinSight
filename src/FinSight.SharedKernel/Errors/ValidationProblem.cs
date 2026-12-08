namespace FinSight.SharedKernel.Errors;

// Java GlobalExceptionHandler.handleMethodArgumentNotValid ve handleProfileValidation AYNI gövdeyi üretir:
// 400, title "Validation failed", detail "One or more fields are invalid.", errors: { alan: [mesajlar] }
public static class ValidationProblem
{
    public static ProblemResponse Create(IReadOnlyDictionary<string, List<string>> errors)
        => new ProblemResponse(400, "Validation failed", "One or more fields are invalid.")
            .WithProperty("errors", errors);

    // @Valid (MethodArgumentNotValidException) hataları Java'da HashMap'e toplanır: alan sırası HashMap yineleme sırasıdır.
    // PATCH /me (ProfileValidationException) LinkedHashMap kullanır: orada ekleme sırası korunur, Create kullanılır.
    public static ProblemResponse CreateFromBeanValidation(IReadOnlyDictionary<string, List<string>> errors)
    {
        var ordered = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var key in Text.JavaHashMapOrder.Order(errors.Keys))
        {
            ordered.Add(key, errors[key]);
        }
        return Create(ordered);
    }
}
