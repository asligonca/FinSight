using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.Modules.Auth;

// Auth modülünün tek giriş noktası (Auth -> User referansı var, tersi yok). Entity ve repository `internal` kalır.
public static class ModuleRegistration
{
    public static IServiceCollection AddAuthModule(this IServiceCollection services)
    {
        // Modülün internal IEntityTypeConfiguration sınıfları tek DbContext modeline katılır (şimdilik boş: entity adım 5'te gelir)
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);
        return services;
    }
}
