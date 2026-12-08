using FinSight.Modules.User.Controllers;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Jobs;
using FinSight.Modules.User.Repositories;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinSight.Modules.User;

// User modülünün tek giriş noktası: Api bunu çağırır, modül kendi servis/entity kaydını yapar. Entity ve repository `internal` kalır.
public static class ModuleRegistration
{
    public static IServiceCollection AddUserModule(this IServiceCollection services)
    {
        // Modülün internal IEntityTypeConfiguration sınıfları tek DbContext modeline katılır
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.TryAddScoped<IUserRepository, UserRepository>();
        services.TryAddScoped<IUserService, UserService>();

        // Java: @Value("${finsight.account.deletion-grace}") — ayar singleton AccountOptions'tan okunur
        services.TryAddSingleton(sp => new AccountDeletionPolicy(sp.GetRequiredService<AccountOptions>().DeletionGrace, sp.GetRequiredService<AccountOptions>().UnverifiedTtl));
        services.TryAddScoped<AccountPurgeJob>();
        services.AddHostedService<AccountPurgeBackgroundService>();

        return services.AddUserWebServices();
    }

    // Web katmanı: controller'ın bulunması, PATCH ayrıştırıcı ve exception -> ProblemDetail eşlemeleri (GlobalExceptionHandler'ın User'a ait kısmı).
    // Veri/iş tarafından ayrı tutulur: web testleri DB ve zamanlanmış iş olmadan bunu kullanır.
    internal static IServiceCollection AddUserWebServices(this IServiceCollection services)
    {
        // Controller başka assembly'de: MVC'ye bildirilir (Api'nin referans taramasına güvenilmez)
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<ProfilePatchParser>();

        services.AddExceptionProblem<EmailAlreadyExistsException>(_ =>
            new ProblemResponse(409, "Email Conflict", "Email already exists").WithProperty("code", "EMAIL_ALREADY_EXISTS"));
        services.AddExceptionProblem<PhoneAlreadyExistsException>(_ =>
            new ProblemResponse(409, "Phone Conflict", "Phone already exists").WithProperty("code", "PHONE_ALREADY_EXISTS"));
        // PATCH /me gövdesi elle doğrulanır; hata biçimi doğrulama filtresiyle aynı (errors: alan -> mesajlar)
        services.AddExceptionProblem<ProfileValidationException>(e => ValidationProblem.Create(e.Errors));
        // Token geçerli ama kullanıcı yok (ör. hesap silindi). Id token'dan geldiği için enumeration riski yok (Ders 41)
        services.AddExceptionProblem<UserNotFoundException>(_ => new ProblemResponse(404, "Not Found", "User not found"));
        return services;
    }
}
