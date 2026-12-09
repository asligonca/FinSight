namespace FinSight.SharedKernel.Errors;

public static class ValidationProblem
{
    public static ProblemResponse Create(IReadOnlyDictionary<string, List<string>> errors)
        => new ProblemResponse(400, "Validation failed", "One or more fields are invalid.")
            .WithProperty("errors", errors);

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
