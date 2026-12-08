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

// Auth modülünün tek giriş noktası (Auth -> User referansı var, tersi yok). Entity ve repository `internal` kalır.
public static class ModuleRegistration
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        // Modülün internal IEntityTypeConfiguration sınıfları tek DbContext modeline katılır
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.AddAuthSecurityServices();
        services.AddAuthDomainServices();
        services.AddAuthMailServices();
        return services.AddAuthWebServices();
    }

    // Web katmanı: controller'ların bulunması ve exception -> ProblemDetail eşlemeleri. Veri/iş tarafından ayrı: web testleri DB'siz bunu kullanır
    internal static IServiceCollection AddAuthWebServices(this IServiceCollection services)
    {
        // Controller başka assembly'de: MVC'ye bildirilir (Api'nin referans taramasına güvenilmez)
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        return services.AddAuthExceptionMappings();
    }

    // Repository'ler ve servisler (istek başına): Java @Service/@Repository. Ayarlar (EmailVerificationOptions, RefreshTokenOptions)
    // ve User modülünün IUserService / AccountDeletionPolicy kaydı önceden yapılmış olmalı (Program: AddUserModule önce).
    internal static IServiceCollection AddAuthDomainServices(this IServiceCollection services)
    {
        services.TryAddScoped<IUserIdentityRepository, UserIdentityRepository>();
        services.TryAddScoped<IEmailVerificationTokenRepository, EmailVerificationTokenRepository>();
        services.TryAddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.TryAddScoped<IRefreshTokenService, RefreshTokenService>();
        services.TryAddScoped<IEmailVerificationService, EmailVerificationService>();
        services.TryAddScoped<IAuthService, AuthService>();
        services.TryAddScoped<IGoogleAuthService, GoogleAuthService>();

        // Süresi dolan refresh token'ların günlük temizliği (REFRESH_TOKEN_CLEANUP_CRON, "-" = kapalı)
        services.TryAddScoped<RefreshTokenCleanupJob>();
        services.AddHostedService<RefreshTokenCleanupBackgroundService>();
        return services;
    }

    // Mail: MailKit gönderici, Razor render, gönderici sınıflar ve commit sonrası dinleyiciler. Ayarlar (MailOptions, AppOptions,
    // EmailVerificationOptions) AddFinSightSettings ile önceden kaydedilmiş olmalı. Hepsi tek örnek: durum tutmazlar.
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

        // Olay başına birden çok dinleyici olabilir: TryAddEnumerable (aynı dinleyici iki kez kaydedilmez)
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAfterCommitHandler<VerificationEmailRequested>, VerificationEmailListener>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAfterCommitHandler<EmailChangeNoticeRequested>, EmailChangeNoticeListener>());
        return services;
    }

    // Güvenlik parçaları. Ayarlar (JwtOptions, RefreshCookieOptions, GoogleOptions) AddFinSightSettings ile önceden kaydedilmiş olmalı.
    internal static IServiceCollection AddAuthSecurityServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IJwtService>(sp => new JwtService(sp.GetRequiredService<JwtOptions>(), sp.GetRequiredService<TimeProvider>()));
        services.TryAddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.TryAddSingleton<IVerificationTokenGenerator, VerificationTokenGenerator>();
        services.TryAddSingleton(sp => new RefreshCookieFactory(sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<RefreshCookieOptions>()));

        // Google JWKS: tek uzun ömürlü HttpClient (bağlantı havuzu ömrü sınırlı: DNS değişimini izler), 10 sn zaman aşımı
        services.TryAddSingleton<IGoogleSigningKeySource>(sp => new HttpGoogleSigningKeySource(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(10) },
            sp.GetRequiredService<GoogleOptions>().JwkSetUri,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<HttpGoogleSigningKeySource>>()));
        services.TryAddSingleton<IGoogleIdTokenVerifier>(sp =>
        {
            var options = sp.GetRequiredService<GoogleOptions>();
            // GOOGLE_CLIENT_ID boşsa özellik kapalı: anahtar kaynağı hiç oluşturulmaz
            var keys = string.IsNullOrWhiteSpace(options.ClientId) ? null : sp.GetRequiredService<IGoogleSigningKeySource>();
            return new GoogleIdTokenVerifier(options.ClientId, keys, sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<GoogleIdTokenVerifier>>());
        });
        return services;
    }

    // GlobalExceptionHandler'ın Auth'a ait kısmı: mesajlar, code ve başlıklar Java ile birebir
    internal static IServiceCollection AddAuthExceptionMappings(this IServiceCollection services)
    {
        // Bekleme süresi dolmadan tekrar gönder. İç mesaj dışarı verilmez, sadece Retry-After saniyesi
        services.AddExceptionProblem<VerificationResendTooSoonException>(e =>
            new ProblemResponse(429, "Too Many Requests", "Verification email was requested too recently, please try again later")
                .WithHeader("Retry-After", e.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)));

        // Hassas işlemde mevcut şifre yanlış. 401 değil 400: 401 token sorunu demektir, frontend oturumu bozmasın
        services.AddExceptionProblem<InvalidCurrentPasswordException>(_ =>
            new ProblemResponse(400, "Invalid Current Password", "Current password is incorrect")
                .WithProperty("code", "INVALID_CURRENT_PASSWORD"));

        // Google ID token geçersiz (sahte, süresi dolmuş, başka uygulamanın). Sebep sızmaz.
        // Not: hassas işlemlerdeki yeniden doğrulamada bu 400'e çevrilir (401 frontend'de refresh döngüsü tetikler)
        services.AddExceptionProblem<GoogleTokenInvalidException>(_ =>
            new ProblemResponse(401, "Authentication Failed", "Google sign-in failed")
                .WithProperty("code", "GOOGLE_TOKEN_INVALID"));

        services.AddExceptionProblem<GoogleSignInUnavailableException>(_ =>
            new ProblemResponse(503, "Service Unavailable", "Google sign-in is not available")
                .WithProperty("code", "GOOGLE_SIGN_IN_UNAVAILABLE"));

        // Şifre doğru ama hesap silinme bekliyor: frontend "geri almak ister misin?" ekranını gösterir (code ile ayırt eder)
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
