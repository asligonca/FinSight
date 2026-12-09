using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Jobs;
using FinSight.Modules.Auth.Mail;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth;

public static class ModuleRegistration
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.AddAuthSecurityServices();
        services.AddAuthDomainServices();
        services.AddAuthMailServices();
        return services.AddAuthWebServices();
    }

    internal static IServiceCollection AddAuthWebServices(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        return services.AddAuthExceptionMappings();
    }

    internal static IServiceCollection AddAuthDomainServices(this IServiceCollection services)
    {
        services.TryAddScoped<IUserIdentityRepository, UserIdentityRepository>();
        services.TryAddScoped<IEmailVerificationTokenRepository, EmailVerificationTokenRepository>();
        services.TryAddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.TryAddScoped<IRefreshTokenService, RefreshTokenService>();
        services.TryAddScoped<IEmailVerificationService, EmailVerificationService>();
        services.TryAddScoped<IAuthService, AuthService>();
        services.TryAddScoped<IGoogleAuthService, GoogleAuthService>();

        services.TryAddScoped<RefreshTokenCleanupJob>();
        services.AddHostedService<RefreshTokenCleanupBackgroundService>();
        return services;
    }

    internal static IServiceCollection AddAuthMailServices(this IServiceCollection services)
    {
        services.TryAddSingleton<IMailSender>(sp => new MailKitMailSender(sp.GetRequiredService<MailOptions>()));
        services.TryAddSingleton<MailTemplateRenderer>();
        services.TryAddSingleton<IMailTemplateRenderer>(sp => sp.GetRequiredService<MailTemplateRenderer>());
        services.TryAddSingleton(sp => new HtmlMailer(
            sp.GetRequiredService<IMailSender>(), sp.GetRequiredService<IMailTemplateRenderer>(), sp.GetRequiredService<MailOptions>()));
        services.TryAddSingleton<IVerificationEmailSender>(sp => new VerificationEmailSender(
            sp.GetRequiredService<HtmlMailer>(), sp.GetRequiredService<AppOptions>(), sp.GetRequiredService<EmailVerificationOptions>()));
        services.TryAddSingleton<IEmailChangeNoticeSender>(sp => new EmailChangeNoticeSender(sp.GetRequiredService<HtmlMailer>()));
        services.TryAddSingleton<IVerifyEmailPages, VerifyEmailPages>();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAfterCommitHandler<VerificationEmailRequested>, VerificationEmailListener>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAfterCommitHandler<EmailChangeNoticeRequested>, EmailChangeNoticeListener>());
        return services;
    }

    internal static IServiceCollection AddAuthSecurityServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IJwtService>(sp => new JwtService(sp.GetRequiredService<JwtOptions>(), sp.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.TryAddSingleton<IVerificationTokenGenerator, VerificationTokenGenerator>();
        services.TryAddSingleton(sp => new RefreshCookieFactory(sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<RefreshCookieOptions>()));

        services.TryAddSingleton<IGoogleSigningKeySource>(sp => new HttpGoogleSigningKeySource(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(10) },
            sp.GetRequiredService<GoogleOptions>().JwkSetUri,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<HttpGoogleSigningKeySource>>()));
        services.TryAddSingleton<IGoogleIdTokenVerifier>(sp =>
        {
            var options = sp.GetRequiredService<GoogleOptions>();
            var keys = string.IsNullOrWhiteSpace(options.ClientId) ? null : sp.GetRequiredService<IGoogleSigningKeySource>();
            return new GoogleIdTokenVerifier(options.ClientId, keys, sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<GoogleIdTokenVerifier>>());
        });
        return services;
    }

    internal static IServiceCollection AddAuthExceptionMappings(this IServiceCollection services)
    {
        services.AddExceptionProblem<VerificationResendTooSoonException>(e =>
            new ProblemResponse(429, "Too Many Requests", "Verification email was requested too recently, please try again later")
                .WithHeader("Retry-After", e.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        services.AddExceptionProblem<InvalidCurrentPasswordException>(_ =>
            new ProblemResponse(400, "Invalid Current Password", "Current password is incorrect")
                .WithProperty("code", "INVALID_CURRENT_PASSWORD"));

        services.AddExceptionProblem<GoogleTokenInvalidException>(_ =>
            new ProblemResponse(401, "Authentication Failed", "Google sign-in failed")
                .WithProperty("code", "GOOGLE_TOKEN_INVALID"));

        services.AddExceptionProblem<GoogleSignInUnavailableException>(_ =>
            new ProblemResponse(503, "Service Unavailable", "Google sign-in is not available")
                .WithProperty("code", "GOOGLE_SIGN_IN_UNAVAILABLE"));

        services.AddExceptionProblem<AccountPendingDeletionException>(e =>
            new ProblemResponse(403, "Account Pending Deletion", "Account is scheduled for deletion")
                .WithProperty("code", "ACCOUNT_PENDING_DELETION")
                .WithProperty("purgeAt", InstantJsonConverter.Format(e.PurgeAt)));

        services.AddExceptionProblem<EmailNotVerifiedException>(_ =>
            new ProblemResponse(403, "Email Not Verified", "Email address must be verified to perform this action")
                .WithProperty("code", "EMAIL_NOT_VERIFIED"));
        return services;
    }
}
