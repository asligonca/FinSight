using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.Modules.User;

// User modülünün tek giriş noktası: Api bunu çağırır, modül kendi servis/entity kaydını yapar. Entity ve repository `internal` kalır.
public static class ModuleRegistration
{
    public static IServiceCollection AddUserModule(this IServiceCollection services)
    {
        // Modülün internal IEntityTypeConfiguration sınıfları tek DbContext modeline katılır (şimdilik boş: entity adım 3'te gelir)
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);
        return services;
    }
}
