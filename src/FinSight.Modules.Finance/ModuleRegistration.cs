using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.Modules.Finance;

public static class ModuleRegistration
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection services)
    {
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        return services;
    }
}
