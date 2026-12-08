using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinSight.SharedKernel.Persistence;

public static class PersistenceRegistration
{
    // Modül, kendi assembly'sindeki IEntityTypeConfiguration sınıflarını modele katar (tekrar çağrı zararsız)
    public static IServiceCollection AddEntityConfigurations(this IServiceCollection services, Assembly assembly)
    {
        GetRegistry(services).Add(assembly);
        return services;
    }

    // Yalnızca testler: filtreyle belirli yapılandırma tiplerini ekler
    public static IServiceCollection AddEntityConfigurations(this IServiceCollection services, Assembly assembly, Func<Type, bool> filter)
    {
        GetRegistry(services).Add(assembly, filter);
        return services;
    }

    // DbContext (scoped), TimeProvider, interceptor, UnitOfWork ve olay kuyruğu. EnsureCreated / EF Migrations YOK: şemayı MigrationRunner kurar.
    public static IServiceCollection AddFinSightPersistence(this IServiceCollection services, string connectionString)
    {
        _ = GetRegistry(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<TimestampSaveChangesInterceptor>();
        services.AddDbContext<FinSightDbContext>((sp, options) => options
            .UseNpgsql(connectionString)
            .ReplaceService<IModelCacheKeyFactory, FinSightModelCacheKeyFactory>()
            .AddInterceptors(sp.GetRequiredService<TimestampSaveChangesInterceptor>()));
        services.TryAddScoped<DomainEvents>();
        services.TryAddScoped<IDomainEvents>(sp => sp.GetRequiredService<DomainEvents>());
        services.TryAddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }

    private static ModelAssemblyRegistry GetRegistry(IServiceCollection services)
    {
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(ModelAssemblyRegistry))?.ImplementationInstance;
        if (existing is ModelAssemblyRegistry registry)
        {
            return registry;
        }
        registry = new ModelAssemblyRegistry();
        services.AddSingleton(registry);
        return registry;
    }
}
