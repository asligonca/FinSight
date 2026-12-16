using FinSight.Modules.Budget.Controllers;
using FinSight.Modules.Budget.Exceptions;
using FinSight.Modules.Budget.Repositories;
using FinSight.Modules.Budget.Services;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinSight.Modules.Budget;

public static class ModuleRegistration
{
    public static IServiceCollection AddBudgetModule(this IServiceCollection services)
    {
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IBudgetRepository, BudgetRepository>();
        services.TryAddScoped<IBudgetService, BudgetService>();
        services.TryAddScoped<IForecastService, ForecastService>();

        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<BudgetRequestParser>();

        services.AddExceptionProblem<BudgetNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Budget not found").WithProperty("code", "BUDGET_NOT_FOUND"));
        services.AddExceptionProblem<BudgetExistsException>(_ =>
            new ProblemResponse(409, "Budget Conflict", "A budget for this category and month already exists").WithProperty("code", "BUDGET_ALREADY_EXISTS"));
        services.AddExceptionProblem<BudgetCategoryNotExpenseException>(_ =>
            new ProblemResponse(400, "Budget Category Invalid", "Budgets can only be set for expense categories").WithProperty("code", "BUDGET_CATEGORY_NOT_EXPENSE"));
        services.AddExceptionProblem<BudgetValidationException>(e => ValidationProblem.Create(e.Errors));
        return services;
    }
}
