namespace FinSight.SharedKernel.Errors;

public static class ValidationProblem
{
    public static ProblemResponse Create(IReadOnlyDictionary<string, List<string>> errors)
        => new ProblemResponse(400, "Validation failed", "One or more fields are invalid.")
            .WithProperty("errors", errors);
}
