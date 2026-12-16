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
        services.TryAddScoped<ITransactionRepository, TransactionRepository>();
        services.TryAddScoped<ITransactionService, TransactionService>();
        services.TryAddScoped<ITransactionImportRepository, TransactionImportRepository>();
        services.TryAddScoped<ITransactionImportService, TransactionImportService>();
        services.TryAddScoped<ICardRepository, CardRepository>();
        services.TryAddScoped<ICardService, CardService>();

        return services.AddFinanceWebServices();
    }

    internal static IServiceCollection AddFinanceWebServices(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<CategoryRequestParser>();
        services.TryAddSingleton<TransactionRequestParser>();
        services.TryAddSingleton<ImportRequestParser>();
        services.TryAddSingleton<CardRequestParser>();

        services.AddExceptionProblem<CategoryNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Category not found").WithProperty("code", "CATEGORY_NOT_FOUND"));
        services.AddExceptionProblem<CategoryNameTakenException>(_ =>
            new ProblemResponse(409, "Category Conflict", "A category with this name already exists").WithProperty("code", "CATEGORY_NAME_TAKEN"));
        services.AddExceptionProblem<CategoryInUseException>(_ =>
            new ProblemResponse(409, "Category In Use", "Category has transactions").WithProperty("code", "CATEGORY_IN_USE"));
        services.AddExceptionProblem<CategoryValidationException>(e => ValidationProblem.Create(e.Errors));
        services.AddExceptionProblem<TransactionNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Transaction not found").WithProperty("code", "TRANSACTION_NOT_FOUND"));
        services.AddExceptionProblem<ImportNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Import not found").WithProperty("code", "IMPORT_NOT_FOUND"));
        services.AddExceptionProblem<CategoryTypeMismatchException>(_ =>
            new ProblemResponse(400, "Category Type Mismatch", "Transaction type must match the category type").WithProperty("code", "CATEGORY_TYPE_MISMATCH"));
        services.AddExceptionProblem<CategoryArchivedException>(_ =>
            new ProblemResponse(400, "Category Archived", "Category is archived").WithProperty("code", "CATEGORY_ARCHIVED"));
        services.AddExceptionProblem<TransactionValidationException>(e => ValidationProblem.Create(e.Errors));
        services.AddExceptionProblem<CardNotFoundException>(_ =>
            new ProblemResponse(404, "Not Found", "Card not found").WithProperty("code", "CARD_NOT_FOUND"));
        services.AddExceptionProblem<CardNameTakenException>(_ =>
            new ProblemResponse(409, "Card Conflict", "A card with this name already exists").WithProperty("code", "CARD_NAME_TAKEN"));
        services.AddExceptionProblem<CardValidationException>(e => ValidationProblem.Create(e.Errors));
        return services;
    }
}
