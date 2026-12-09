using System.Globalization;
using FinSight.SharedKernel.Security;

namespace FinSight.Api.Security;

public sealed class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public const string SubjectClaim = "sub";

    public long UserId
    {
        get
        {
            var subject = accessor.HttpContext?.User.FindFirst(SubjectClaim)?.Value;
            if (subject is not null
                && long.TryParse(subject, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var userId))
            {
                return userId;
            }
            throw new InvalidOperationException("Authenticated principal has no valid numeric 'sub' claim");
        }
    }
}

public static class CurrentUserRegistration
{
    public static IServiceCollection AddCurrentUser(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
        return services;
    }
}
