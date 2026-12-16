using FinSight.Modules.Analytics.Controllers;
using FinSight.Modules.Analytics.Exceptions;
using FinSight.Modules.Analytics.Services;
using FinSight.SharedKernel.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinSight.Modules.Analytics;

public static class ModuleRegistration
{
    public static IServiceCollection AddAnalyticsModule(this IServiceCollection services)
    {
        services.TryAddScoped<IAnalyticsService, AnalyticsService>();

        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<AnalyticsRequestParser>();
        services.AddExceptionProblem<AnalyticsValidationException>(e => ValidationProblem.Create(e.Errors));
        return services;
    }
}
