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

public static class ModuleRegistration
{
    public static IServiceCollection AddUserModule(this IServiceCollection services)
    {
        services.AddEntityConfigurations(typeof(ModuleRegistration).Assembly);

        services.TryAddScoped<IUserRepository, UserRepository>();
        services.TryAddScoped<IUserService, UserService>();

        services.TryAddSingleton(sp => new AccountDeletionPolicy(sp.GetRequiredService<AccountOptions>().DeletionGrace, sp.GetRequiredService<AccountOptions>().UnverifiedTtl));
        services.TryAddScoped<AccountPurgeJob>();
        services.AddHostedService<AccountPurgeBackgroundService>();

        return services.AddUserWebServices();
    }

    internal static IServiceCollection AddUserWebServices(this IServiceCollection services)
    {
        services.AddControllers().AddApplicationPart(typeof(ModuleRegistration).Assembly);
        services.TryAddSingleton<ProfilePatchParser>();

        services.AddExceptionProblem<EmailAlreadyExistsException>(_ =>
            new ProblemResponse(409, "Email Conflict", "Email already exists").WithProperty("code", "EMAIL_ALREADY_EXISTS"));
        services.AddExceptionProblem<PhoneAlreadyExistsException>(_ =>
            new ProblemResponse(409, "Phone Conflict", "Phone already exists").WithProperty("code", "PHONE_ALREADY_EXISTS"));
        services.AddExceptionProblem<ProfileValidationException>(e => ValidationProblem.Create(e.Errors));
        services.AddExceptionProblem<UserNotFoundException>(_ => new ProblemResponse(404, "Not Found", "User not found"));
        return services;
    }
}
