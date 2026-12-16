using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.Modules.Finance.Services;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinSight.Modules.Finance;

public static class ModuleRegistration
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection services)
    {
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICategoryRepository, CategoryRepository>();
        services.TryAddScoped<ICategoryService, CategoryService>();

        return services.AddFinanceWebServices();
    }

    internal static IServiceCollection AddFinanceWebServices(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<CategoryRequestParser>();

        services.AddExceptionProblem<CategoryNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Category not found").WithProperty("code", "CATEGORY_NOT_FOUND"));
        services.AddExceptionProblem<CategoryNameTakenException>(_ =>
            new ProblemResponse(409, "Category Conflict", "A category with this name already exists").WithProperty("code", "CATEGORY_NAME_TAKEN"));
        services.AddExceptionProblem<CategoryInUseException>(_ =>
            new ProblemResponse(409, "Category In Use", "Category has transactions").WithProperty("code", "CATEGORY_IN_USE"));
        services.AddExceptionProblem<CategoryValidationException>(e => ValidationProblem.Create(e.Errors));
        return services;
    }
}
