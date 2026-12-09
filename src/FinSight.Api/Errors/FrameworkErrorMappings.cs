using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Web;

namespace FinSight.Api.Errors;

public static class FrameworkErrorMappings
{
    public static IServiceCollection AddFrameworkErrorMappings(this IServiceCollection services)
    {
        services.AddExceptionProblem<ForbiddenException>(_ => Forbidden());
        services.AddExceptionProblem<AuthenticationRequiredException>(_ => Unauthorized());
        services.AddExceptionProblem<BadCredentialsException>(_ =>
            new ProblemResponse(401, "Authentication Failed", "Invalid email or password"));
        return services;
    }

    public static ProblemResponse Unauthorized()
        => new ProblemResponse(401, "Unauthorized", "Authentication required: token is missing, invalid or expired")
            .WithHeader("WWW-Authenticate", "Bearer");

    public static ProblemResponse Forbidden()
        => new(403, "Forbidden", "You do not have permission to access this resource");
}
