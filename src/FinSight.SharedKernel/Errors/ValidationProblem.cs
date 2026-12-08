namespace FinSight.SharedKernel.Errors;

// Java GlobalExceptionHandler.handleMethodArgumentNotValid ve handleProfileValidation AYNI gövdeyi üretir:
// 400, title "Validation failed", detail "One or more fields are invalid.", errors: { alan: [mesajlar] }
public static class ValidationProblem
{
    public static ProblemResponse Create(IReadOnlyDictionary<string, List<string>> errors)
        => new ProblemResponse(400, "Validation failed", "One or more fields are invalid.")
            .WithProperty("errors", errors);
}
