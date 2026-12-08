using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Web;

namespace FinSight.Api.Errors;

// Java GlobalExceptionHandler'ın Api'ye ait (modül bağımsız) eşlemeleri. Okunamayan gövde, 404/405/415 ve yakalanmayan hata
// ProblemDetailsMiddleware'de; burada exception tabanlı genel eşlemeler. Modül exception eşlemeleri modüllerin kendi
// kaydında (AddExceptionProblem) sonraki adımlarda eklenir.
public static class FrameworkErrorMappings
{
    public static IServiceCollection AddFrameworkErrorMappings(this IServiceCollection services)
    {
        // Spring AccessDeniedException -> 403 (Java handleAccessDenied)
        services.AddExceptionProblem<ForbiddenException>(_ => Forbidden());
        return services;
    }

    public static ProblemResponse Forbidden()
        => new(403, "Forbidden", "You do not have permission to access this resource");
}
