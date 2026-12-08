using Microsoft.Extensions.DependencyInjection;

namespace FinSight.SharedKernel.Errors;

// Java @ExceptionHandler(X.class) kayıtlarının karşılığı. Modüller kendi exception tiplerini buraya eşler;
// SharedKernel hiçbir modül tipini bilmez. Spring gibi EN YAKIN (en özel) tip kazanır: BadCredentials > Authentication.
public sealed class ExceptionProblemRegistry
{
    private readonly Dictionary<Type, Func<Exception, ProblemResponse>> _mappings = [];

    public void Register<TException>(Func<TException, ProblemResponse> map)
        where TException : Exception
    {
        _mappings[typeof(TException)] = e => map((TException)e);
    }

    public bool TryMap(Exception exception, out ProblemResponse problem)
    {
        for (var type = exception.GetType(); type is not null; type = type.BaseType)
        {
            if (_mappings.TryGetValue(type, out var map))
            {
                problem = map(exception);
                return true;
            }
        }
        problem = null!;
        return false;
    }
}

public static class ExceptionProblemRegistration
{
    // Singleton kayıt defteri; her modül AddExceptionProblem çağrılarıyla ekler (çağrı sırası önemsiz)
    public static IServiceCollection AddExceptionProblem<TException>(this IServiceCollection services, Func<TException, ProblemResponse> map)
        where TException : Exception
    {
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(ExceptionProblemRegistry))?.ImplementationInstance;
        var registry = existing as ExceptionProblemRegistry;
        if (registry is null)
        {
            registry = new ExceptionProblemRegistry();
            services.AddSingleton(registry);
        }
        registry.Register(map);
        return services;
    }
}
