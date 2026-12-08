using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Web;

namespace FinSight.Api.Errors;

// Java GlobalExceptionHandler'ın Api'ye ait (modül bağımsız) eşlemeleri. Okunamayan gövde, 404/405/415 ve yakalanmayan hata
// ProblemDetailsMiddleware'de; burada exception tabanlı genel eşlemeler (Spring Security: AccessDenied, Authentication,
// BadCredentials). Modül exception eşlemeleri modüllerin kendi kaydında (AddExceptionProblem).
public static class FrameworkErrorMappings
{
    public static IServiceCollection AddFrameworkErrorMappings(this IServiceCollection services)
    {
        // Spring AccessDeniedException -> 403 (Java handleAccessDenied)
        services.AddExceptionProblem<ForbiddenException>(_ => Forbidden());
        // Spring AuthenticationException -> 401 + WWW-Authenticate: Bearer
        services.AddExceptionProblem<AuthenticationRequiredException>(_ => Unauthorized());
        // Spring BadCredentialsException (daha özel olduğu için yukarıdakinden önce seçilir) -> 401, başlık YOK (Java'da da yok)
        services.AddExceptionProblem<BadCredentialsException>(_ =>
            new ProblemResponse(401, "Authentication Failed", "Invalid email or password"));
        return services;
    }

    // Token yok / sahte / süresi dolmuş: hepsi aynı gövde, iç sebep dışarı çıkmaz. JwtBearer OnChallenge da bunu kullanır
    public static ProblemResponse Unauthorized()
        => new ProblemResponse(401, "Unauthorized", "Authentication required: token is missing, invalid or expired")
            .WithHeader("WWW-Authenticate", "Bearer");

    public static ProblemResponse Forbidden()
        => new(403, "Forbidden", "You do not have permission to access this resource");
}
